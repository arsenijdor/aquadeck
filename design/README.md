# Дизайн

## Палітра — тільки чорний і білий плюс сірі рівні

| Токен | HEX | Використання |
|---|---|---|
| Bg | `#000000` | фон вікна |
| Surface | `#0A0A0A` | картки, панелі |
| SurfaceAlt | `#141414` | наведення, виділення |
| Border | `#262626` | роздільники, рамки |
| Text | `#FFFFFF` | основний текст |
| TextMuted | `#8C8C8C` | вторинний текст, підписи |
| Danger | `#FF4D4D` | тільки помилки |

## Сітка і розміри

- Вікно 1100x700, мінімум 900x600.
- Сайдбар 260 px, пункт 40 px, відступи 12.
- Картка анімації 160x120 (прев'ю 128x64 + підпис).
- Закруглення 8 px, рамки 1 px `#262626`.
- Шрифт Segoe UI Variable: заголовки 18/22 semi-bold, текст 13/15.

## Іконки

Векторні `Path`, штрих 1.5 px, монохром. Жодних кольорових емодзі в інтерфейсі.

## Тон

Спокійний «приладовий» інтерфейс: багато повітря, мінімум декору, акцент — білий.
Як OLED: чорний фон, білі штрихи.

## Макети

Скриншоти збираються самим застосунком (без скриншотів екрана).
У режимі `--shot` підставляється вигадана плата (`192.168.1.57`, `A0B1C2D3E4F5`,
мережі `HomeWiFi` / `Neighbour_5G` / `Cafe_Guest`), тому в макетах немає справжніх
IP, MAC і SSID власника.

```powershell
cd app
dotnet run --project AquaDeck.App -- --shot ..\design\shot-uk.png --lang uk
dotnet run --project AquaDeck.App -- --shot ..\design\shot-en.png --lang en
dotnet run --project AquaDeck.App -- --shot ..\design\shot-catalog.png --lang uk --expanded 0
dotnet run --project AquaDeck.App -- --shot ..\design\shot-connect-found.png --lang uk --section connect --demo found-outdated
```

- `shot-uk.png`, `shot-en.png` — каталог, український та англійський інтерфейс
- `shot-catalog.png` — каталог з розкритою карткою і кнопкою відправлення
- `shot-connect-idle.png` — екран підключення, плату не шукали
- `shot-connect-found.png` — плату знайдено, прошивка старіша: «Прошити плату»
- `shot-connect-uptodate.png` — прошивка актуальна: прошивку пропускаємо, йдемо до WiFi
- `shot-connect-confirm.png` — підтвердження прошивки
- `shot-connect-flashing.png` — прогрес прошивки
- `shot-connect-wifi.png` — майстер WiFi: список мереж і поле пароля
- `shot-connect-wifi-done.png` — плата онлайн і прив'язана до ПК

Далі з'являться макети каталогу з реальними файлами анімацій.
