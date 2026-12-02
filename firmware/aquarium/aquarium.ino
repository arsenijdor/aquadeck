/*
  Акваріум для ESP8266 (ESP-12F / NodeMCU / Wemos D1 mini) + OLED 1.3" I2C 128x64

  Рибка намальована символами (як на фото): "(o)))>" - око, зябра, хвіст.
  Плаває повільно й по-диванному: по прямій, відбиваючись від усіх чотирьох
  країв екрана, під час відскоку розвертається в інший бік.
  З рота вилітають бульбашки, знизу гойдаються водорості.

  Підключення:
    OLED VCC -> 3V3
    OLED GND -> GND
    OLED SDA -> D2  (GPIO4)
    OLED SCL -> D1  (GPIO5)

  Бібліотека: U8g2 (Library Manager -> "U8g2" by oliver).
  Панель 1.3" - це SH1106 (перевірено), тому OLED_SH1106 1.
*/

#include <Arduino.h>
#include <Wire.h>
#include <U8g2lib.h>
#include <ESP8266WiFi.h>

// ======================== налаштування ========================

#define OLED_SH1106   1        // 1 = 1.3" SH1106, 0 = SSD1306 (0.96")
#define OLED_ADDR     0x3C     // якщо екран мовчить - спробуй 0x3D
#define I2C_SDA       4        // D2
#define I2C_SCL       5        // D1
#define I2C_CLOCK     400000UL

#define TARGET_FPS    30
#define BRIGHTNESS    255      // 0..255, уночі 40-60 вистачає
#define USE_WIFI      0        // 1 = залишити WiFi (OTA, налагодження), 0 = вимкнути
#define MAX_BUBBLES   14
#define WEED_COUNT    3

// ---- рибка ----
// Шрифт: helvR08 - рядок ~11 px, це рівно в 1.5 раза менше за попередні 16.
// У рядку тільки ASCII: drawStr у U8g2 малює БАЙТИ, а не UTF-8,
// тому "°" (два байти C2 B0) вилазив як "Â°" - та сама зайва літера.
static const uint8_t *FISH_FONT = u8g2_font_helvR08_tf;

// Голова з боку руху, хвіст ззаду.
// Око - "o" (тонке кільце, ~5 px): між дрібним "°" і великим "O".
static const char *FISH_LEFT  = "<o)))><";   // пливе вліво: око ліворуч
static const char *FISH_RIGHT = "><(((o>";   // дзеркало, пливе вправо

float fishVX = 7.5f;            // швидкість по X, px/сек (повільно!)
float fishVY = 4.0f;            // швидкість по Y, px/сек

// ---- хвиля ----
// Хвиля біжить по символах, а не гойдає рибку цілком:
// у кожного символа своя фаза, зсунута на WAVE_STEP.
const float WAVE_AMP  = 2.5f;   // амплітуда на символ, px
const float WAVE_SPD  = 3.2f;   // швидкість бігу хвилі, рад/сек
const float WAVE_STEP = 0.7f;   // зсув фази на символ, рад
#define FISH_GAP   2            // додатковий відступ між символами, px

#if OLED_SH1106
U8G2_SH1106_128X64_NONAME_F_HW_I2C u8g2(U8G2_R0, U8X8_PIN_NONE, I2C_SCL, I2C_SDA);
#else
U8G2_SSD1306_128X64_NONAME_F_HW_I2C u8g2(U8G2_R0, U8X8_PIN_NONE, I2C_SCL, I2C_SDA);
#endif

static const int16_t SW = 128;
static const int16_t SH = 64;

// ======================== стан ========================

float t = 0.0f;

float fishX  = 18.0f;           // лівий верх тексту
float fishY  = 22.0f;
int16_t fishLineH = 14;         // висота рядка, рахується в setup()
int16_t fishBoxW  = 30;         // ширина рибки, рахується в setup()
int16_t fishStep  = 8;          // крок між символами, рахується в setup()
uint8_t fishLen   = 7;          // скільки символів у рибці

struct Bubble {
  bool  on;
  float x, y;
  float vy;
  float r;
  float amp;
  float ph;
};
Bubble bubbles[MAX_BUBBLES];
uint32_t nextAmbient = 0;

struct Weed { int16_t x; int16_t h; float ph; float amp; };
Weed weeds[WEED_COUNT] = {
  { 16, 13, 0.0f, 6.0f },
  { 52,  9, 1.7f, 4.5f },
  {104, 15, 3.1f, 7.0f },
};

// ======================== допоміжне ========================

int scanI2C() {
  Serial.println(F("[i2c] scan:"));
  int found = 0;
  for (uint8_t a = 1; a < 127; a++) {
    Wire.beginTransmission(a);
    if (Wire.endTransmission() == 0) {
      Serial.printf("[i2c]  0x%02X\n", a);
      if (!found) found = a;
    }
  }
  if (!found) Serial.println(F("[i2c] скан пустой (панель может не отвечать ACK и при этом работать)"));
  return found;
}

const char* fishStr() { return fishVX >= 0 ? FISH_RIGHT : FISH_LEFT; }

void spawnBubble(float x, float y, float r) {
  for (int i = 0; i < MAX_BUBBLES; i++) {
    Bubble &b = bubbles[i];
    if (b.on) continue;
    b.on  = true;
    b.x   = x;
    b.y   = y;
    b.r   = r;
    b.vy  = 7.0f + (random(0, 900) / 100.0f);   // 7..16 px/сек
    b.amp = 0.8f + (random(0, 170) / 100.0f);
    b.ph  = random(0, 628) / 100.0f;
    return;
  }
}

// фонові бульбашки з дна: великі рідше, дрібні частіше
float ambientBubbleRadius() {
  static const uint8_t pick[10] = { 1, 1, 1, 2, 2, 2, 3, 3, 4, 1 };
  return (float)pick[random(0, 10)];
}

// ======================== малювання ========================

void drawWeed(const Weed &w) {
  int16_t pxx = w.x, pyy = SH - 1;
  for (int16_t i = 1; i <= w.h; i++) {
    float k  = (float)i / (float)w.h;
    int16_t y = SH - 1 - i;
    int16_t x = w.x + (int16_t)lroundf(sinf(t * 1.4f + w.ph + k * 4.2f) * w.amp * k * k);
    u8g2.drawLine(pxx, pyy, x, y);
    pxx = x;
    pyy = y;
  }
}

void drawBubble(const Bubble &b) {
  int16_t x = (int16_t)lroundf(b.x + sinf(b.ph + b.y * 0.13f) * b.amp);
  int16_t y = (int16_t)lroundf(b.y);
  int     r = (int)b.r;

  if (y > SH + 2) return;
  if (r <= 1) {
    u8g2.drawPixel(x, y);
  } else {
    u8g2.drawCircle(x, y, r);
    if (r >= 3) u8g2.drawPixel(x - r + 1, y - r + 1);
  }
}

void updateAndDrawBubbles(float dt) {
  for (int i = 0; i < MAX_BUBBLES; i++) {
    Bubble &b = bubbles[i];
    if (!b.on) continue;
    b.y -= b.vy * dt;
    if (b.y < -5.0f) { b.on = false; continue; }
    drawBubble(b);
  }
}

// ======================== setup / loop ========================

void setup() {
  Serial.begin(115200);
  delay(150);
  Serial.println(F("\n=== aquarium ==="));

#if !USE_WIFI
  WiFi.mode(WIFI_OFF);
  WiFi.forceSleepBegin();
  delay(1);
#endif

  randomSeed(micros());

  Wire.begin(I2C_SDA, I2C_SCL);
  Wire.setClock(I2C_CLOCK);

  // скан - тільки для налагодження: панель на старті може не відповісти ACK,
  // але дані приймати при цьому вміє, тому малювання від нього не залежить
  int addr = scanI2C();
  if (addr) {
    u8g2.setI2CAddress((uint8_t)addr << 1);
  } else {
    u8g2.setI2CAddress(OLED_ADDR << 1);
  }
  u8g2.begin();
  u8g2.setBusClock(I2C_CLOCK);   // U8g2 сам виставляє швидкість на кожній передачі
  u8g2.setContrast(BRIGHTNESS);
  u8g2.setFont(FISH_FONT);

  // висота рядка = підйом над базовою лінією мінус спуск (спуск від'ємний)
  fishLineH = u8g2.getAscent() - u8g2.getDescent();

  // символи малюємо по одному з фіксованим кроком -> відступ між ними рівний
  fishLen = (uint8_t)strlen(FISH_LEFT);
  int16_t maxCharW = 0;
  for (const char *s = FISH_LEFT; *s; s++) {
    char one[2] = { *s, 0 };
    int16_t w = (int16_t)u8g2.getStrWidth(one);
    if (w > maxCharW) maxCharW = w;
  }
  fishStep = maxCharW + FISH_GAP;
  fishBoxW = (int16_t)(fishStep * (fishLen - 1) + maxCharW);
  Serial.printf("[fish] %s  %d симв., шаг %d -> %dx%d px\n",
                fishStr(), fishLen, fishStep, fishBoxW, fishLineH);

  u8g2.clearBuffer();
  u8g2.sendBuffer();

  uint32_t now = millis();
  nextAmbient = now + 1500;
}

void loop() {
  static uint32_t lastMs = millis();

  uint32_t now = millis();
  float dt = (now - lastMs) / 1000.0f;
  if (dt > 0.1f) dt = 0.1f;
  lastMs = now;
  t += dt;

  // --- рибка: рух по прямій з відскоками від країв (DVD) ---
  float h = (float)fishLineH;
  const float m = WAVE_AMP;        // запас під хвилю, щоб не вилізати за екран

  fishX += fishVX * dt;
  fishY += fishVY * dt;

  if (fishX <= 0.0f)          { fishX = 0.0f;               fishVX = fabsf(fishVX); }
  if (fishX >= SW - fishBoxW) { fishX = SW - fishBoxW;      fishVX = -fabsf(fishVX); }
  if (fishY <= m)             { fishY = m;                  fishVY = fabsf(fishVY); }
  if (fishY >= SH - h - m)    { fishY = SH - h - m;         fishVY = -fabsf(fishVY); }

  // напрямок міг змінитися на відскоку - рядок інший
  const char *str = fishStr();

  // --- бульбашки: тільки з дна, рибка сама їх більше не пускає ---
  if (now >= nextAmbient) {
    spawnBubble(random(6, SW - 6), SH - 2, ambientBubbleRadius());
    nextAmbient = now + 1600 + random(0, 1800);
  }

  // --- кадр ---
  u8g2.clearBuffer();
  for (int i = 0; i < WEED_COUNT; i++) drawWeed(weeds[i]);
  updateAndDrawBubbles(dt);

  // рибка: символи малюємо по одному, у кожного своя фаза ->
  // хвиля біжить по рибці, а не гойдає її цілком
  int16_t fx = (int16_t)lroundf(fishX);
  int16_t baseY = (int16_t)lroundf(fishY) + u8g2.getAscent();
  for (uint8_t i = 0; i < fishLen; i++) {
    char one[2] = { str[i], 0 };
    int16_t dy = (int16_t)lroundf(sinf(t * WAVE_SPD + (float)i * WAVE_STEP) * WAVE_AMP);
    u8g2.drawStr(fx + i * fishStep, baseY + dy, one);
  }

  u8g2.sendBuffer();

  // --- тримаємо частоту кадрів ---
  uint32_t spent = millis() - now;
  uint32_t frameMs = 1000 / TARGET_FPS;
  if (spent < frameMs) delay(frameMs - spent);
}
