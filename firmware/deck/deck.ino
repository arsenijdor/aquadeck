/*
  AquaDeck firmware 2.2 — «deck»

  Два способи показати картинку:
    • сцена — рух рахує сама плата (акваріум і відскок), він ніколи не зациклюється;
    • кадри — анімацію малює застосунок і заливає блобом AQD1, плата її програє.

  Плата вміє:
    • знайомитися із застосунком по USB (протокол рядками, \t як роздільник);
    • сканувати мережі та підключатися до WiFi за командою з ПК;
    • зберігати ключ прив'язки: той ПК, який прошив плату, отримує доступ по HTTP;
    • грати сцени й кадри, пам'ятати, що показувала до перезавантаження.

  USB-протокол (115200 8N1, рядки через \n, поля через \t):
    → PING                     ← PONG\tdeck\t<fw>\t<mac>
    → INFO                     ← INFO\t<fw>\t<mac>\t<ip>\t<wifi>\t<paired>\t<rssi>\tanim=<n>\tscene=<id>
    → PAIR\t<key>              ← OK
    → SCAN                     ← SCAN_BEGIN, NET\t<ssid>\t<rssi>\t<enc>..., SCAN_END
    → CONNECT\t<ssid>\t<pass>  ← OK\t<ip> | ERR\t<auth|timeout|badargs>
    → FORGET                   ← OK
    → STATUS                   ← STATUS\t<wifi>\t<ip>\t<ssid>\t<paired>
    → REBOOT                   ← OK

  HTTP (тільки якщо WiFi піднято, з ключем X-Key):
    GET  /api/info   GET /api/ping
    POST /api/anim          (multipart, поле file) — залити анімацію кадрами
    POST /api/anim/clear    — стерти анімацію, повернутися до акваріума
    POST /api/scene         (тіло: aquarium | bounce | frames) — перемкнути сцену
*/

#include <Arduino.h>
#include <Wire.h>
#include <U8g2lib.h>
#include <ESP8266WiFi.h>
#include <ESP8266WebServer.h>
#include <ESP8266mDNS.h>
#include <EEPROM.h>
#include <LittleFS.h>

#include "deck_types.h"

#define FW_VERSION      "2.2.4"

// Який драйвер екрана збирати. За замовчуванням SH1106 (1.3"), а SSD1306 (0.96")
// вмикається прапорцем збирання: -DDISPLAY_SSD1306=1 (див. flash.ps1 -Profile ssd1306).
#if defined(DISPLAY_SSD1306) && DISPLAY_SSD1306
#define OLED_SH1106     0
#else
#define OLED_SH1106     1
#endif
#define OLED_ADDR       0x3C

// Піни I2C можна перекрити збиранням (-DI2C_SDA=…), якщо плата розведена інакше
#ifndef I2C_SDA
#define I2C_SDA         4        // D2
#endif
#ifndef I2C_SCL
#define I2C_SCL         5        // D1
#endif
#define I2C_CLOCK       400000UL

#define TARGET_FPS      30
#define BRIGHTNESS      255
#define MAX_BUBBLES     14
#define WEED_COUNT      3
#define CFG_MAGIC       0x41514431u    // 'AQD1'
#define CONNECT_TIMEOUT 20000UL

#if OLED_SH1106
U8G2_SH1106_128X64_NONAME_F_HW_I2C u8g2(U8G2_R0, U8X8_PIN_NONE, I2C_SCL, I2C_SDA);
#else
U8G2_SSD1306_128X64_NONAME_F_HW_I2C u8g2(U8G2_R0, U8X8_PIN_NONE, I2C_SCL, I2C_SDA);
#endif

static const int16_t SW = 128;
static const int16_t SH = 64;

// ======================== конфіг в EEPROM ========================

struct Config {
  uint32_t magic;
  char     ssid[33];
  char     pass[65];
  char     key[33];
  uint8_t  paired;
  uint8_t  brightness;
  uint8_t  lastScene;      // що показували до перезавантаження (колишній reserved)
  uint8_t  reserved;
};

Config cfg;

void loadConfig() {
  EEPROM.begin(sizeof(Config));
  EEPROM.get(0, cfg);
  if (cfg.magic != CFG_MAGIC) {
    memset(&cfg, 0, sizeof(cfg));
    cfg.magic = CFG_MAGIC;
    cfg.brightness = BRIGHTNESS;
    EEPROM.put(0, cfg);
    EEPROM.commit();
  }
  cfg.ssid[32] = 0;
  cfg.pass[64] = 0;
  cfg.key[32] = 0;
}

void saveConfig() {
  EEPROM.put(0, cfg);
  EEPROM.commit();
}

// ======================== стан ========================

ESP8266WebServer server(80);

bool     hasWifi     = false;
bool     connecting  = false;
uint32_t connectStart = 0;
String   statusText;
uint32_t statusUntil = 0;

float t = 0.0f;

// ---- сцена «акваріум» ----
static const uint8_t *FISH_FONT = u8g2_font_helvR08_tf;
static const char *FISH_LEFT  = "<o)))><";
static const char *FISH_RIGHT = "><(((o>";
float fishVX = 7.5f;
float fishVY = 4.0f;
const float WAVE_AMP  = 2.5f;
const float WAVE_SPD  = 3.2f;
const float WAVE_STEP = 0.7f;
#define FISH_GAP 2

float fishX = 18.0f;
float fishY = 22.0f;
int16_t fishLineH = 11;
int16_t fishBoxW = 50;
int16_t fishStep = 8;
uint8_t fishLen = 7;

Bubble bubbles[MAX_BUBBLES];
uint32_t nextAmbient = 0;

Weed weeds[WEED_COUNT] = {
  { 16, 13, 0.0f, 6.0f },
  { 52,  9, 1.7f, 4.5f },
  {104, 15, 3.1f, 7.0f },
};

// ======================== анімація з флеша ========================

#define ANIM_PATH       "/anim/play.bin"
#define ANIM_TMP        "/anim/in.tmp"
#define ANIM_MAX_FRAMES 150
#define ANIM_MAX_UPLOAD (256 * 1024)   // стеля заливки: захищаємо 1 МБ LittleFS від випадкового сміття
#define ANIM_W          128
#define ANIM_H          64
#define ANIM_STRIDE     16
#define ANIM_BYTES      (ANIM_STRIDE * ANIM_H)

// 0 - сцена «акваріум» (за замовчуванням), 1 - кадри з флеша, 2 - сцена «відскок»
// Сцени рахує сама плата: рух безперервний і ніколи не зациклюється.
#define SCENE_AQUARIUM 0
#define SCENE_FRAMES   1
#define SCENE_BOUNCE   2
uint8_t  currentScene = SCENE_AQUARIUM;

// сцена «відскок»: квадратик сам стрибає по екрану
const int16_t BOUNCE_SIZE = 6;
float bounceX = 10, bounceY = 10;
float bounceVX = 42, bounceVY = 29;
bool     animReady = false;
uint16_t animFrameCount = 0;
uint16_t animFrameMs = 33;
uint32_t animOffsets[ANIM_MAX_FRAMES];
uint32_t animIndex = 0;
uint32_t animNext = 0;
uint8_t  animBuf[ANIM_BYTES];
uint8_t  animComp[ANIM_BYTES + 8];
File     animFile;
File     uploadFile;

// Перемикання сцени із запам'ятовуванням: після перезавантаження плата покаже те саме.
void setScene(uint8_t scene) {
  if (scene > SCENE_BOUNCE) scene = SCENE_AQUARIUM;
  if (scene == SCENE_FRAMES && !animReady) scene = SCENE_AQUARIUM;
  if (currentScene == scene) return;

  currentScene = scene;
  if (cfg.lastScene != scene) {
    cfg.lastScene = scene;
    saveConfig();
  }
}

bool parseAnimHeader(File &f) {
  uint8_t h[12];
  if (f.read(h, sizeof(h)) != sizeof(h)) return false;
  if (memcmp(h, "AQD1", 4) != 0) return false;
  animFrameCount = (uint16_t)(h[4] | (h[5] << 8));
  // порядок полів як в AnimationBlob: magic, кадри, ширина, висота, тривалість.
  // Раніше тривалість читалася з h[8..9], де лежить висота: кадри йшли по 64 мс
  // замість 33, тобто вдвічі повільніше, ніж у прев'ю застосунку.
  uint16_t width  = (uint16_t)(h[6] | (h[7] << 8));
  uint16_t height = (uint16_t)(h[8] | (h[9] << 8));
  animFrameMs     = (uint16_t)(h[10] | (h[11] << 8));
  // розмір кадру в плеєрі жорстко 128x64: блоб інших розмірів дасть сміття на екрані,
  // тому такий файл чесно відкидаємо, а не малюємо як вийде
  if (width != ANIM_W || height != ANIM_H) return false;
  if (animFrameCount == 0 || animFrameCount > ANIM_MAX_FRAMES) return false;
  if (animFrameMs < 10) animFrameMs = 33;

  for (uint16_t i = 0; i < animFrameCount; i++) {
    // зсув указує на поле довжини кадру, інакше декодер прочитає дані як довжину
    animOffsets[i] = (uint32_t)f.position();
    uint8_t b[2];
    if (f.read(b, sizeof(b)) != sizeof(b)) return false;
    uint16_t len = (uint16_t)(b[0] | (b[1] << 8));
    if (len == 0 || len > sizeof(animComp)) return false;
    if (!f.seek(f.position() + len, SeekSet)) return false;
  }
  return true;
}

bool loadAnim() {
  animReady = false;
  if (animFile) animFile.close();
  if (!LittleFS.exists(ANIM_PATH)) return false;
  animFile = LittleFS.open(ANIM_PATH, "r");
  if (!animFile) return false;
  if (!parseAnimHeader(animFile)) {
    animFile.close();
    return false;
  }
  animReady = true;
  animIndex = 0;
  animNext = 0;
  return true;
}

void clearAnim() {
  animReady = false;
  animFrameCount = 0;
  if (animFile) animFile.close();
  if (LittleFS.exists(ANIM_PATH)) LittleFS.remove(ANIM_PATH);
  if (LittleFS.exists(ANIM_TMP)) LittleFS.remove(ANIM_TMP);
}

// RLE: байт 0x00..0x7F — скопіювати N+1 байт, 0x80..0xFF — повторити N-0x7F разів
bool decodeFrame(uint16_t index, uint8_t *out, uint16_t outLen) {
  if (!animFile || index >= animFrameCount) return false;
  if (!animFile.seek(animOffsets[index], SeekSet)) return false;

  uint8_t lb[2];
  if (animFile.read(lb, sizeof(lb)) != sizeof(lb)) return false;
  uint16_t len = (uint16_t)(lb[0] | (lb[1] << 8));
  if (len == 0 || len > sizeof(animComp)) return false;
  if (animFile.read(animComp, len) != len) return false;

  uint16_t written = 0;
  uint16_t pos = 0;
  while (pos < len && written < outLen) {
    uint8_t c = animComp[pos++];
    if (c < 0x80) {
      uint16_t n = (uint16_t)(c + 1);
      while (n-- > 0 && pos < len && written < outLen) out[written++] = animComp[pos++];
    } else {
      uint16_t n = (uint16_t)(c - 0x7F);
      if (pos >= len) break;
      uint8_t v = animComp[pos++];
      while (n-- > 0 && written < outLen) out[written++] = v;
    }
  }
  while (written < outLen) out[written++] = 0;
  return true;
}

void drawBounce(float dt) {
  bounceX += bounceVX * dt;
  bounceY += bounceVY * dt;

  if (bounceX <= 0)                        { bounceX = 0;                        bounceVX = fabsf(bounceVX); }
  if (bounceX >= SW - BOUNCE_SIZE)         { bounceX = SW - BOUNCE_SIZE;         bounceVX = -fabsf(bounceVX); }
  if (bounceY <= 0)                        { bounceY = 0;                        bounceVY = fabsf(bounceVY); }
  if (bounceY >= SH - BOUNCE_SIZE)         { bounceY = SH - BOUNCE_SIZE;         bounceVY = -fabsf(bounceVY); }

  u8g2.drawBox((int16_t)lroundf(bounceX), (int16_t)lroundf(bounceY), BOUNCE_SIZE, BOUNCE_SIZE);
}

void drawAnimation(uint32_t now) {
  if (now >= animNext || animNext == 0) {
    if (animNext != 0) {
      animIndex = (animIndex + 1) % animFrameCount;
    }
    decodeFrame((uint16_t)animIndex, animBuf, sizeof(animBuf));
    animNext = now + animFrameMs;
  }
  // drawXBM чекає XBM-розкладку (16 байт на рядок), drawBitmap - інше!
  u8g2.drawXBM(0, 0, ANIM_W, ANIM_H, animBuf);
}

// ======================== утиліти ========================

void setStatus(const String &text, uint32_t ms = 5000) {
  statusText = text;
  statusUntil = millis() + ms;
  Serial.printf("LOG\t%s\n", text.c_str());
}

String macString() {
  uint8_t mac[6];
  WiFi.macAddress(mac);
  char buf[18];
  snprintf(buf, sizeof(buf), "%02X%02X%02X%02X%02X%02X",
           mac[0], mac[1], mac[2], mac[3], mac[4], mac[5]);
  return String(buf);
}

String encName(uint8_t enc) {
  switch (enc) {
    case ENC_TYPE_NONE: return "open";
    case ENC_TYPE_WEP:  return "wep";
    case ENC_TYPE_TKIP: return "wpa";
    case ENC_TYPE_CCMP: return "wpa2";
    default:            return "wpa2";
  }
}

// ======================== WiFi ========================

size_t uploadBytes = 0;
bool   uploadTooBig = false;

void handleAnimUpload() {
  HTTPUpload &up = server.upload();
  if (up.status == UPLOAD_FILE_START) {
    if (LittleFS.exists(ANIM_TMP)) LittleFS.remove(ANIM_TMP);
    uploadFile = LittleFS.open(ANIM_TMP, "w");
    uploadBytes = 0;
    uploadTooBig = false;
    Serial.printf("LOG\tupload start open=%d\n", uploadFile ? 1 : 0);
  } else if (up.status == UPLOAD_FILE_WRITE) {
    if (uploadFile) {
      uploadBytes += uploadFile.write(up.buf, up.currentSize);
      if (uploadBytes > ANIM_MAX_UPLOAD) {
        // файл уже не влізе в розумні рамки - закриваємо й прибираємо, відповість handleAnimDone
        uploadTooBig = true;
        uploadFile.close();
        LittleFS.remove(ANIM_TMP);
        Serial.printf("LOG\tupload too big (%u)\n", (unsigned)uploadBytes);
      }
    }
  } else if (up.status == UPLOAD_FILE_END) {
    if (uploadFile) {
      uploadFile.close();
      Serial.printf("LOG\tupload end bytes=%u exists=%d\n",
                    (unsigned)uploadBytes, LittleFS.exists(ANIM_TMP) ? 1 : 0);
    }
  } else if (up.status == UPLOAD_FILE_ABORTED) {
    if (uploadFile) uploadFile.close();
    if (LittleFS.exists(ANIM_TMP)) LittleFS.remove(ANIM_TMP);
    Serial.println("LOG\tupload aborted");
  }
}

void handleAnimDone() {
  if (cfg.paired && server.header("X-Key") != cfg.key) {
    if (LittleFS.exists(ANIM_TMP)) LittleFS.remove(ANIM_TMP);
    server.send(403, "text/plain", "forbidden");
    return;
  }

  if (uploadTooBig) {
    uploadTooBig = false;
    server.send(413, "text/plain", "too big");
    return;
  }

  if (!LittleFS.exists(ANIM_TMP)) {
    server.send(400, "text/plain", "no file");
    return;
  }

  File check = LittleFS.open(ANIM_TMP, "r");
  bool ok = check && parseAnimHeader(check);
  uint16_t frames = animFrameCount;
  if (check) check.close();

  if (!ok) {
    LittleFS.remove(ANIM_TMP);
    server.send(400, "text/plain", "bad format");
    return;
  }

  if (LittleFS.exists(ANIM_PATH)) LittleFS.remove(ANIM_PATH);
  if (!LittleFS.rename(ANIM_TMP, ANIM_PATH)) {
    server.send(500, "text/plain", "rename failed");
    return;
  }

  currentScene = SCENE_AQUARIUM;         // якщо файл не прочитався, відкочуємося на акваріум
  if (loadAnim()) setScene(SCENE_FRAMES);
  bool decoded = decodeFrame(0, animBuf, sizeof(animBuf));
  uint32_t h = 2166136261u;
  for (uint16_t i = 0; i < sizeof(animBuf); i++) { h ^= animBuf[i]; h *= 16777619u; }
  Serial.printf("LOG\tdecode0=%d frames=%u off0=%u fnv=%08X\n",
                decoded ? 1 : 0, (unsigned)animFrameCount, (unsigned)animOffsets[0], (unsigned)h);
  setStatus(String("anim ") + String(frames), 5000);
  Serial.printf("LOG\tanim loaded frames=%u size=%u\n", (unsigned)frames, (unsigned)(LittleFS.open(ANIM_PATH, "r").size()));
  server.send(200, "text/plain", "OK " + String(frames));
}

void handleScene() {
  if (cfg.paired && server.header("X-Key") != cfg.key) {
    server.send(403, "text/plain", "forbidden");
    return;
  }

  String body = server.arg("plain");
  body.trim();

  if (body == "aquarium") {
    setScene(SCENE_AQUARIUM);
    setStatus("aquarium", 4000);
    server.send(200, "text/plain", "OK aquarium");
    return;
  }

  if (body == "bounce") {
    setScene(SCENE_BOUNCE);
    setStatus("bounce", 4000);
    server.send(200, "text/plain", "OK bounce");
    return;
  }

  // порожнє тіло або "frames" — повернутися до залитої анімації
  if (body.length() == 0 || body == "frames") {
    if (!animReady) {
      server.send(409, "text/plain", "no frames");
      return;
    }
    setScene(SCENE_FRAMES);
    server.send(200, "text/plain", "OK frames");
    return;
  }

  server.send(400, "text/plain", "unknown scene");
}

void handleAnimClear() {
  if (cfg.paired && server.header("X-Key") != cfg.key) {
    server.send(403, "text/plain", "forbidden");
    return;
  }
  clearAnim();
  setScene(SCENE_AQUARIUM);
  setStatus("aquarium", 4000);
  server.send(200, "text/plain", "OK");
}

void startHttp() {
  if (!hasWifi) return;

  // ESP8266WebServer не розбирає заголовки, доки їх не оголосять явно:
  // без collectHeaders server.header("X-Key") завжди порожній.
  // У ядрі 3.x collectHeaders - варіативний шаблон, імена передаються рядками.
  server.collectHeaders("X-Key");

  server.on("/api/ping", HTTP_GET, []() {
    if (cfg.paired && server.header("X-Key") != cfg.key) {
      server.send(403, "text/plain", "forbidden");
      return;
    }
    server.send(200, "text/plain", "pong");
  });

  server.on("/api/scene", HTTP_POST, handleScene);
  server.on("/api/anim", HTTP_POST, handleAnimDone, handleAnimUpload);
  server.on("/api/anim/clear", HTTP_POST, handleAnimClear);

  server.on("/api/info", HTTP_GET, []() {
    if (cfg.paired && server.header("X-Key") != cfg.key) {
      server.send(403, "text/plain", "forbidden");
      return;
    }
    String body = "fw=" FW_VERSION "\nmac=" + macString() +
                  "\nip=" + WiFi.localIP().toString() +
                  "\nrssi=" + String(WiFi.RSSI()) +
                  "\nplaying=" + (currentScene == SCENE_BOUNCE ? "bounce"
                                  : (currentScene == SCENE_FRAMES ? "frames" : "aquarium")) +
                  "\nframes=" + String(animReady ? animFrameCount : 0) + "\n";
    server.send(200, "text/plain", body);
  });

  server.onNotFound([]() { server.send(404, "text/plain", "not found"); });
  server.begin();

  if (MDNS.begin("aquadeck")) {
    MDNS.addService("http", "tcp", 80);
  }
}

void onWifiConnected() {
  hasWifi = true;
  connecting = false;
  startHttp();
  setStatus(String("WiFi ") + WiFi.localIP().toString(), 6000);
}

void tryAutoConnect() {
  if (!cfg.ssid[0]) return;
  setStatus(String("WiFi ") + cfg.ssid, 4000);
  WiFi.mode(WIFI_STA);
  // ім'я в мережі: і mDNS, і DHCP-ім'я однакові, щоб застосунок знаходив плату
  // по aquadeck.local, а не по IP, який роутер може видати інший
  WiFi.hostname("aquadeck");
  WiFi.setSleepMode(WIFI_NONE_SLEEP);   // тримаємо з'єднання живим (підглянуто в svitlo)
  WiFi.setAutoReconnect(true);
  WiFi.begin(cfg.ssid, cfg.pass);
  connecting = true;
  connectStart = millis();
}

void doScan() {
  // Скан не перериває поточне підключення: disconnect перед ним рвав зв'язок,
  // і наступний CONNECT ішов довгим шляхом, який на цій платі не піднімався.
  WiFi.mode(WIFI_STA);

  setStatus("scan...", 8000);
  int n = WiFi.scanNetworks(false, true);

  Serial.println("SCAN_BEGIN");
  for (int i = 0; i < n; i++) {
    // BSSID/канал/код шифрування потрібні для діагностики: застосунок читає перші поля,
    // решту бачить лише людина в моніторі порту
    Serial.printf("NET\t%s\t%d\t%s\t%d\t%s\t%d\n",
                  WiFi.SSID(i).c_str(), WiFi.RSSI(i), encName(WiFi.encryptionType(i)).c_str(),
                  (int)WiFi.encryptionType(i), WiFi.BSSIDstr(i).c_str(), WiFi.channel(i));
  }
  Serial.println("SCAN_END");
  WiFi.scanDelete();
  setStatus(String("networks: ") + String(n), 4000);
}

int connectError = 0;

bool doConnect(const char *ssid, const char *pass) {
  setStatus(String("WiFi ") + ssid, 25000);
  connectError = 0;

  // Плата могла щойно завантажитися й уже піднімає збережену мережу.
  // Якщо влізти з begin посеред цього, асоціація ламається - даємо їй завершити.
  uint32_t settle = millis();
  while (connecting && WiFi.status() != WL_CONNECTED && millis() - settle < 12000) {
    delay(100);
  }

  // Якщо вже сидимо на цій мережі - перепідключатися не треба: повторний begin
  // збиває асоціацію (перевірено на живій платі).
  if (WiFi.status() == WL_CONNECTED && WiFi.SSID() == String(ssid)) {
    strncpy(cfg.ssid, ssid, sizeof(cfg.ssid) - 1);
    strncpy(cfg.pass, pass, sizeof(cfg.pass) - 1);
    saveConfig();
    onWifiConnected();
    return true;
  }

  // Мінімальний рецепт: тільки mode + begin. Будь-які disconnect/persistent перед
  // begin на цій платі приводили до WL_WRONG_PASSWORD (перевірено покроково).
  WiFi.mode(WIFI_STA);
  WiFi.hostname("aquadeck");
  WiFi.setSleepMode(WIFI_NONE_SLEEP);
  WiFi.begin(ssid, pass);

  uint32_t started = millis();
  int last = -100;
  while (millis() - started < CONNECT_TIMEOUT) {
    wl_status_t status = WiFi.status();
    if ((int)status != last) {
      last = (int)status;
      Serial.printf("LOG\twifi=%d\n", last);
    }
    if (status == WL_CONNECTED) {
      strncpy(cfg.ssid, ssid, sizeof(cfg.ssid) - 1);
      strncpy(cfg.pass, pass, sizeof(cfg.pass) - 1);
      saveConfig();
      WiFi.setAutoReconnect(true);
      onWifiConnected();
      return true;
    }
    delay(100);
    // екран не чіпаємо: блокуюче підключення, картинка завмирає на цей час
  }

  connectError = last;
  setStatus(String("WiFi err ") + String(connectError), 6000);
  return false;
}

// ======================== USB-протокол ========================

void sendInfo() {
  Serial.printf("INFO\t%s\t%s\t%s\t%d\t%d\t%d\tanim=%u scene=%s\n",
                FW_VERSION, macString().c_str(),
                WiFi.localIP().toString().c_str(),
                hasWifi ? 1 : 0, cfg.paired ? 1 : 0, WiFi.RSSI(),
                animReady ? (unsigned)animFrameCount : 0,
                currentScene == SCENE_BOUNCE ? "bounce"
                  : (currentScene == SCENE_FRAMES && animReady ? "frames" : "aquarium"));
}

void sendStatus() {
  Serial.printf("STATUS\t%d\t%s\t%s\t%d\n",
                hasWifi ? 1 : 0,
                WiFi.localIP().toString().c_str(),
                cfg.ssid, cfg.paired ? 1 : 0);
}

void handleLine(String line) {
  if (!line.length()) return;

  // розбиваємо по табулятору: [0] команда, далі аргументи
  String parts[4];
  int count = 0;
  int start = 0;
  for (int i = 0; i <= (int)line.length() && count < 4; i++) {
    if (i == (int)line.length() || line[i] == '\t') {
      parts[count++] = line.substring(start, i);
      start = i + 1;
    }
  }

  const String &cmd = parts[0];
  if (cmd.isEmpty()) return;

  if (cmd == "PING") {
    Serial.printf("PONG\tdeck\t%s\t%s\n", FW_VERSION, macString().c_str());

  } else if (cmd == "INFO") {
    sendInfo();

  } else if (cmd == "STATUS") {
    sendStatus();

  } else if (cmd == "PAIR") {
    if (count < 2 || parts[1].isEmpty()) {
      Serial.println("ERR\tbadargs");
      return;
    }
    strncpy(cfg.key, parts[1].c_str(), sizeof(cfg.key) - 1);
    cfg.paired = 1;
    saveConfig();
    Serial.println("OK");
    setStatus("paired", 4000);

  } else if (cmd == "SCAN") {
    doScan();

  } else if (cmd == "CONNECT") {
    if (count < 3) {
      Serial.println("ERR\tbadargs");
      return;
    }

    if (doConnect(parts[1].c_str(), parts[2].c_str())) {
      Serial.printf("OK\t%s\n", WiFi.localIP().toString().c_str());
    } else {
      Serial.printf("ERR\t%d\n", connectError);
    }

  } else if (cmd == "FORGET") {
    memset(cfg.ssid, 0, sizeof(cfg.ssid));
    memset(cfg.pass, 0, sizeof(cfg.pass));
    memset(cfg.key, 0, sizeof(cfg.key));
    cfg.paired = 0;
    saveConfig();
    WiFi.disconnect(true, true);
    hasWifi = false;
    server.stop();
    Serial.println("OK");
    setStatus("forgotten", 4000);

  } else if (cmd == "REBOOT") {
    Serial.println("OK");
    Serial.flush();
    delay(200);
    ESP.restart();

  } else {
    Serial.println("ERR\tunknown");
  }
}

void pollSerial() {
  static String line;
  while (Serial.available()) {
    char c = (char)Serial.read();
    if (c == '\n') {
      handleLine(line);
      line = "";
    } else if (c != '\r') {
      if (line.length() < 200) line += c;
    }
  }
}

// ======================== малювання ========================

// ---- сцена «акваріум»: рибка з символів, хвиля по них, бульбашки, водорості ----

const char* fishStr() { return fishVX >= 0 ? FISH_RIGHT : FISH_LEFT; }

void spawnBubble(float x, float y, float r) {
  for (int i = 0; i < MAX_BUBBLES; i++) {
    Bubble &b = bubbles[i];
    if (b.on) continue;
    b.on = true;
    b.x = x; b.y = y; b.r = r;
    b.vy = 7.0f + (random(0, 900) / 100.0f);
    b.amp = 0.8f + (random(0, 170) / 100.0f);
    b.ph = random(0, 628) / 100.0f;
    return;
  }
}

void drawWeed(const Weed &w) {
  int16_t px = w.x, py = SH - 1;
  for (int16_t i = 1; i <= w.h; i++) {
    float k = (float)i / (float)w.h;
    int16_t y = SH - 1 - i;
    int16_t x = w.x + (int16_t)lroundf(sinf(t * 1.4f + w.ph + k * 4.2f) * w.amp * k * k);
    u8g2.drawLine(px, py, x, y);
    px = x; py = y;
  }
}

void updateAndDrawBubbles(float dt) {
  for (int i = 0; i < MAX_BUBBLES; i++) {
    Bubble &b = bubbles[i];
    if (!b.on) continue;
    b.y -= b.vy * dt;
    if (b.y < -5.0f) { b.on = false; continue; }
    int16_t x = (int16_t)lroundf(b.x + sinf(b.ph + b.y * 0.13f) * b.amp);
    int16_t y = (int16_t)lroundf(b.y);
    int r = (int)b.r;
    if (r <= 1) u8g2.drawPixel(x, y);
    else {
      u8g2.drawCircle(x, y, r);
      if (r >= 3) u8g2.drawPixel(x - r + 1, y - r + 1);
    }
  }
}

void drawAquarium(float dt) {
  u8g2.setFont(FISH_FONT);   // плашка статусу перемикає шрифт на 6x10 — повертаємо свій

  if (millis() >= nextAmbient) {
    spawnBubble(random(6, SW - 6), SH - 2, (float)(1 + random(0, 2)));
    nextAmbient = millis() + 1600 + random(0, 1800);
  }

  for (int i = 0; i < WEED_COUNT; i++) drawWeed(weeds[i]);
  updateAndDrawBubbles(dt);

  // рибка: летить по обох осях і відбивається від країв, швидкість не залежить від fps
  float h = (float)fishLineH;
  const float m = WAVE_AMP;
  fishX += fishVX * dt;
  fishY += fishVY * dt;
  if (fishX <= 0.0f)          { fishX = 0.0f;          fishVX = fabsf(fishVX); }
  if (fishX >= SW - fishBoxW) { fishX = SW - fishBoxW; fishVX = -fabsf(fishVX); }
  if (fishY <= m)             { fishY = m;             fishVY = fabsf(fishVY); }
  if (fishY >= SH - h - m)    { fishY = SH - h - m;    fishVY = -fabsf(fishVY); }

  const char *str = fishStr();
  int16_t fx = (int16_t)lroundf(fishX);
  int16_t baseY = (int16_t)lroundf(fishY) + u8g2.getAscent();
  for (uint8_t i = 0; i < fishLen; i++) {
    char one[2] = { str[i], 0 };
    int16_t dy = (int16_t)lroundf(sinf(t * WAVE_SPD + (float)i * WAVE_STEP) * WAVE_AMP);
    u8g2.drawStr(fx + i * fishStep, baseY + dy, one);
  }
}

void drawScene(float frameDt) {
  u8g2.clearBuffer();

  if (currentScene == SCENE_BOUNCE) {
    drawBounce(frameDt);
  } else if (currentScene == SCENE_FRAMES && animReady) {
    drawAnimation(millis());
  } else {
    t += frameDt;
    drawAquarium(frameDt);
  }

  // --- статус поверх сцени ---
  if (statusText.length() && millis() < statusUntil) {
    u8g2.setFont(u8g2_font_6x10_tf);
    int16_t w = u8g2.getStrWidth(statusText.c_str()) + 8;
    if (w > SW) w = SW;
    u8g2.setDrawColor(0);
    u8g2.drawBox(2, 2, w, 13);
    u8g2.setDrawColor(1);
    u8g2.drawFrame(2, 2, w, 13);
    u8g2.drawStr(6, 12, statusText.c_str());
  }

  u8g2.sendBuffer();
}

// ======================== setup / loop ========================

void setup() {
  Serial.begin(115200);
  delay(120);
  Serial.printf("\nBOOT\tdeck\t%s\t%s\n", FW_VERSION, macString().c_str());

  loadConfig();
  randomSeed(micros());

  Wire.begin(I2C_SDA, I2C_SCL);
  Wire.setClock(I2C_CLOCK);
  u8g2.setI2CAddress(OLED_ADDR << 1);
  u8g2.begin();
  u8g2.setBusClock(I2C_CLOCK);
  u8g2.setContrast(cfg.brightness ? cfg.brightness : BRIGHTNESS);
  u8g2.setFont(FISH_FONT);

  // розміри рибки рахуємо за справжнім шрифтом: так рядок із символів
  // займає рівно ту ширину, за якою рахуються відскоки від країв
  fishLineH = u8g2.getAscent() - u8g2.getDescent();
  fishLen = (uint8_t)strlen(FISH_LEFT);
  int16_t maxCharW = 0;
  for (const char *s = FISH_LEFT; *s; s++) {
    char one[2] = { *s, 0 };
    int16_t w = (int16_t)u8g2.getStrWidth(one);
    if (w > maxCharW) maxCharW = w;
  }
  fishStep = maxCharW + FISH_GAP;
  fishBoxW = (int16_t)(fishStep * (fishLen - 1) + maxCharW);

  nextAmbient = millis() + 1200;

  // У цьому ядрі begin() без параметрів: якщо файлова система порожня - форматуємо
  if (!LittleFS.begin()) {
    Serial.println("LOG\tfs format");
    LittleFS.format();
    LittleFS.begin();
  }

  // Повертаємо те, що показували до перезавантаження: сцену або кадри
  bool restored = loadAnim();
  currentScene = SCENE_AQUARIUM;
  if (cfg.lastScene == SCENE_BOUNCE) {
    currentScene = SCENE_BOUNCE;
  } else if (cfg.lastScene == SCENE_FRAMES && restored) {
    currentScene = SCENE_FRAMES;
  }
  Serial.printf("LOG\tboot scene=%u frames=%u\n",
                (unsigned)currentScene, (unsigned)(restored ? animFrameCount : 0));

  if (cfg.ssid[0]) tryAutoConnect();
  else setStatus("USB setup", 6000);
}

void loop() {
  uint32_t now = millis();

  pollSerial();

  if (connecting) {
    if (WiFi.status() == WL_CONNECTED) {
      onWifiConnected();
    } else if (now - connectStart > CONNECT_TIMEOUT) {
      connecting = false;
      setStatus("WiFi timeout", 5000);
    }
  }

  if (hasWifi) {
    server.handleClient();
    MDNS.update();
  }

  // кадр малюємо ~30 разів на секунду
  static uint32_t lastFrame = 0;
  static uint32_t drawn = 0;
  static uint32_t maxGap = 0;
  static uint32_t prevDraw = 0;
  if (now - lastFrame >= (1000 / TARGET_FPS)) {
    // Крок анімації рахуємо за часом МІЖ КАДРАМИ. Раніше сюди потрапляв dt циклу,
    // а цикл із увімкненим WiFi крутиться в рази частіше за кадри - рух був у рази повільніший.
    float frameDt = (now - lastFrame) / 1000.0f;
    if (frameDt > 0.1f) frameDt = 0.1f;
    lastFrame = now;
    if (prevDraw && now - prevDraw > maxGap) maxGap = now - prevDraw;
    prevDraw = now;
    drawScene(frameDt);
    drawn++;
  }

  // раз на секунду друкуємо FPS і найгіршу паузу між кадрами - видно ривки
  static uint32_t fpsWindow = 0;
  if (now - fpsWindow >= 1000) {
    if (currentScene == SCENE_BOUNCE) {
      Serial.printf("LOG\tfps=%u maxgap=%ums heap=%u bx=%.1f by=%.1f\n",
                    (unsigned)drawn, (unsigned)maxGap, (unsigned)ESP.getFreeHeap(),
                    bounceX, bounceY);
    } else {
      Serial.printf("LOG\tfps=%u maxgap=%ums heap=%u\n",
                    (unsigned)drawn, (unsigned)maxGap, (unsigned)ESP.getFreeHeap());
    }
    drawn = 0;
    maxGap = 0;
    fpsWindow = now;
  }
}
