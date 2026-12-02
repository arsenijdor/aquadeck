// Диагностика: включает отладочный вывод SDK и печатает причину отказа.
#include <ESP8266WiFi.h>

static const char *SSID = "YOUR_SSID";
static const char *PASS = "YOUR_PASSWORD";

void setup() {
  Serial.begin(115200);
  Serial.setDebugOutput(true);   // SDK начинает печатать причину отказа
  delay(300);
  Serial.println();
  Serial.println("=== wiftest debug ===");
  Serial.print("SSID: ");
  Serial.println(SSID);
  Serial.print("pass len: ");
  Serial.println(strlen(PASS));

  WiFi.persistent(false);
  WiFi.mode(WIFI_STA);
  WiFi.begin(SSID, PASS);

  uint32_t started = millis();
  int last = -100;
  while (millis() - started < 25000) {
    int status = (int)WiFi.status();
    if (status != last) {
      last = status;
      Serial.printf("[status=%d]\n", status);
    }
    if (status == WL_CONNECTED) break;
    delay(200);
  }

  if (WiFi.status() == WL_CONNECTED) {
    Serial.print("RESULT CONNECTED ip=");
    Serial.println(WiFi.localIP());
  } else {
    Serial.print("RESULT FAILED status=");
    Serial.println(last);
  }
}

void loop() {
  delay(1000);
}
