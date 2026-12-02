using System.ComponentModel;
using System.Globalization;

namespace AquaDeck.App.Localization;

/// <summary>
/// Рядки інтерфейсу англійською та українською.
/// У XAML береться через індексатор: {Binding Source={x:Static loc:Loc.I}, Path=[nav.catalog]}.
/// Зміна мови смикає властивість "Item[]", і всі прив'язки перечитуються.
/// </summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc I { get; } = new();

    private static readonly Dictionary<string, Dictionary<string, string>> Strings = new()
    {
        ["en"] = new()
        {
            ["app.title"] = "AquaDeck",
            ["app.tagline"] = "Monochrome animations for your desk",
            ["stage.badge"] = "M4 · UI skeleton",
            ["nav.catalog"] = "Catalog",
            ["nav.creator"] = "Creator",
            ["nav.animations"] = "ANIMATIONS",
            ["catalog.title"] = "Catalog",
            ["catalog.hint"] = "Demo animations for now — real ones will come from the board and the catalog.",
            ["creator.title"] = "Animation creator",
            ["creator.hint"] = "Draw on a 128×64 canvas, add frames and send them to the board. Only white on black — same as the screen.",
            ["creator.name"] = "Name",
            ["creator.save"] = "Save",
            ["creator.send"] = "To board",
            ["creator.tools"] = "BRUSHES",
            ["creator.tool.pencil"] = "pencil",
            ["creator.tool.eraser"] = "eraser",
            ["creator.tool.line"] = "line",
            ["creator.tool.rect"] = "rect",
            ["creator.tool.oval"] = "oval",
            ["creator.tool.fill"] = "fill",
            ["creator.tool.text"] = "text",
            ["creator.size"] = "SIZE",
            ["creator.dither"] = "checker 50%",
            ["creator.frames"] = "FRAMES",
            ["creator.frame.add"] = "+ frame",
            ["creator.frame.copy"] = "copy",
            ["creator.frame.clear"] = "clear",
            ["creator.frame.delete"] = "delete",
            ["creator.frame.left"] = "Move frame left",
            ["creator.frame.right"] = "Move frame right",
            ["creator.keys"] = "← → frames · Space play/stop · right-drag: select a region and move it to the next frame · Ctrl+Z undo",
            ["creator.selection.moved"] = "Region moved to the next frame",
            ["creator.frames.limit"] = "Frame limit reached (150)",
            ["creator.speed"] = "SPEED",
            ["creator.fps"] = "fps",
            ["creator.play"] = "Play",
            ["creator.stop"] = "Stop",
            ["creator.grid"] = "grid",
            ["creator.onion"] = "onion",
            ["creator.undo"] = "Undo (Ctrl+Z)",
            ["creator.redo"] = "Redo (Ctrl+Y)",
            ["creator.text.hint"] = "Click the canvas and type: Latin letters, digits, punctuation. Enter — new line, Esc — done.",
            ["creator.saved"] = "Saved to catalog",
            ["creator.save.failed"] = "Could not save",
            ["creator.send.noDevice"] = "No board connected — first connect it in the catalog",
            ["creator.defaultName"] = "My animation",
            ["creator.demoName"] = "AQUADECK demo",

            ["update.check"] = "Check for updates",
            ["update.install"] = "Update to {0}",
            ["update.checking"] = "Checking for updates…",
            ["update.latest"] = "You have the latest version",
            ["update.available"] = "Version {0} is available",
            ["update.downloading"] = "Downloading update",
            ["update.restarting"] = "Installing and restarting…",
            ["update.notInstalled"] = "Updates work only in the installed version (Setup)",
            ["update.noSource"] = "Update source is not set up yet",
            ["update.failed"] = "Update failed",
            ["board.screen"] = "Screen",
            ["board.sh1106"] = "1.3″ SH1106",
            ["board.ssd1306"] = "0.96″ SSD1306",
            ["device.none"] = "No board connected",
            ["device.connect"] = "Connect board",
            ["anim.aqua"] = "Aquarium",
            ["anim.checker"] = "Checkerboard",
            ["anim.ripple"] = "Ripple",
            ["anim.bounce"] = "Bounce",
            ["anim.user"] = "Your animation",
            ["meta.frames"] = "frames",
            ["meta.scene"] = "live scene, motion on the board",
            ["meta.seconds"] = "s",

            ["device.connected"] = "Board is connected",
            ["connect.title"] = "Connect board",
            ["connect.hint"] = "Plug the board in by USB and press search — we find exactly our board by its answer.",
            ["connect.search"] = "Search board",
            ["connect.searching"] = "Looking for a board...",
            ["connect.notfound.short"] = "No board found",
            ["connect.notfound.hint"] = "Check the cable and the driver (CH340/CP2102), and that no other program holds the port.",
            ["connect.found"] = "Board found",
            ["connect.found.hint"] = "The board is talking to us. Next step is flashing the current firmware.",
            ["connect.flash"] = "Flash board",
            ["connect.confirm.title"] = "Flash the board?",
            ["connect.confirm.text"] = "The current firmware will be replaced and the board will restart. It takes a few seconds.",
            ["connect.confirm.yes"] = "Yes, flash",
            ["connect.confirm.no"] = "Cancel",
            ["connect.flashing"] = "Flashing...",
            ["connect.verifying"] = "Checking the board...",
            ["connect.verify.failed"] = "The board did not answer after flashing. Try again or check the cable.",
            ["connect.done"] = "Firmware flashed",
            ["connect.done.hint"] = "The board runs the new firmware. Next step is Wi-Fi setup.",
            ["connect.error"] = "Something went wrong",
            ["connect.firmware.missing"] = "Firmware is missing in Resources/firmware",
            ["connect.esptool.missing"] = "esptool not found — put tools/esptool.exe near the app",
            ["connect.esptool.ready"] = "esptool found",
            ["connect.back"] = "Back to catalog",

            ["connect.wifi.title"] = "Wi-Fi setup",
            ["connect.wifi.scanning"] = "Scanning networks from the board...",
            ["connect.wifi.choose"] = "Pick your network",
            ["connect.wifi.empty"] = "No networks found. Try scanning again.",
            ["connect.wifi.password"] = "Password",
            ["connect.wifi.connect"] = "Connect",
            ["connect.wifi.rescan"] = "Scan again",
            ["connect.wifi.connecting"] = "Connecting the board to Wi-Fi...",
            ["connect.wifi.failed"] = "Could not connect: wrong password or the network is out of range.",
            ["connect.wifi.err.nossid"] = "Network not found. Move closer or scan again.",
            ["connect.wifi.err.failed"] = "The board could not join this network. Try again.",
            ["connect.wifi.err.password"] = "Wrong password for this network.",
            ["connect.wifi.err.timeout"] = "The board did not connect in time. Try again.",
            ["connect.wifi.err.silent"] = "The board did not answer over USB. Check the cable.",
            ["connect.wifi.pairfailed"] = "Connected, but pairing failed. Try again.",
            ["connect.wifi.done"] = "Board is online and paired with this PC",
            ["connect.wifi.ip"] = "IP address",
            ["connect.wifi.key"] = "Device key",
            ["connect.wifi.ready"] = "Now the app can send animations over Wi-Fi.",
            ["connect.finish"] = "Go to catalog",
            ["connect.verify.pending"] = "Checking board access...",
            ["connect.upToDate"] = "Firmware is up to date",
            ["connect.upToDate.hint"] = "The board already runs the latest firmware — no need to flash it again.",
            ["connect.continueWifi"] = "Continue to Wi-Fi",
            ["connect.reflash"] = "Force reflash",
            ["connect.verify.ok"] = "Board is protected: only this computer can send to it",
            ["connect.verify.bad"] = "Pairing check failed: the board accepted requests without the key. Try pairing again.",

            ["catalog.detail.send"] = "Send to board",
            ["catalog.send.checking"] = "Checking the board...",
            ["catalog.send.noDevice"] = "No paired board — connect it first",
            ["catalog.send.offline"] = "Board is offline",
            ["catalog.send.soon"] = "Board is online. Frame transfer lands in the next step.",
            ["catalog.send.uploading"] = "Uploading animation...",
            ["catalog.send.done"] = "Animation is on the board",
            ["catalog.send.scene"] = "Scene is running on the board",
            ["catalog.send.failed"] = "Upload failed",
            ["catalog.history"] = "UPLOAD HISTORY",
            ["catalog.history.empty"] = "Nothing sent yet",
        },
        ["uk"] = new()
        {
            ["app.title"] = "AquaDeck",
            ["app.tagline"] = "Монохромні анімації для столу",
            ["stage.badge"] = "M4 · каркас інтерфейсу",
            ["nav.catalog"] = "Каталог",
            ["nav.creator"] = "Креатор",
            ["nav.animations"] = "АНІМАЦІЇ",
            ["catalog.title"] = "Каталог",
            ["catalog.hint"] = "Поки що демо-анімації — справжні прийдуть з плати та каталогу.",
            ["creator.title"] = "Креатор анімацій",
            ["creator.hint"] = "Малюєте на полотні 128×64, додаєте кадри й відправляєте на плату. Тільки біле по чорному — як на екрані.",
            ["creator.name"] = "Назва",
            ["creator.save"] = "Зберегти",
            ["creator.send"] = "На плату",
            ["creator.tools"] = "ПЕНЗЛІ",
            ["creator.tool.pencil"] = "олівець",
            ["creator.tool.eraser"] = "ластик",
            ["creator.tool.line"] = "лінія",
            ["creator.tool.rect"] = "прямокутник",
            ["creator.tool.oval"] = "еліпс",
            ["creator.tool.fill"] = "заливка",
            ["creator.tool.text"] = "текст",
            ["creator.size"] = "РОЗМІР",
            ["creator.dither"] = "через піксель",
            ["creator.frames"] = "КАДРИ",
            ["creator.frame.add"] = "+ кадр",
            ["creator.frame.copy"] = "копія",
            ["creator.frame.clear"] = "очистити",
            ["creator.frame.delete"] = "видалити",
            ["creator.frame.left"] = "Пересунути кадр ліворуч",
            ["creator.frame.right"] = "Пересунути кадр праворуч",
            ["creator.keys"] = "← → кадри · Пробіл — грати/стоп · права кнопка: виділити область і перенести в наступний кадр · Ctrl+Z — назад",
            ["creator.selection.moved"] = "Область перенесено в наступний кадр",
            ["creator.frames.limit"] = "Досягнуто межу кадрів (150)",
            ["creator.speed"] = "ШВИДКІСТЬ",
            ["creator.fps"] = "к/с",
            ["creator.play"] = "Грати",
            ["creator.stop"] = "Стоп",
            ["creator.grid"] = "сітка",
            ["creator.onion"] = "слід",
            ["creator.undo"] = "Відмінити (Ctrl+Z)",
            ["creator.redo"] = "Повторити (Ctrl+Y)",
            ["creator.text.hint"] = "Клікніть на полотні й пишіть: латиниця, цифри, знаки. Enter — новий рядок, Esc — готово.",
            ["creator.saved"] = "Збережено в каталог",
            ["creator.save.failed"] = "Не вдалося зберегти",
            ["creator.send.noDevice"] = "Плата не підключена — спершу підключіть її в каталозі",
            ["creator.defaultName"] = "Моя анімація",
            ["creator.demoName"] = "Демо AQUADECK",

            ["update.check"] = "Перевірити оновлення",
            ["update.install"] = "Оновити до {0}",
            ["update.checking"] = "Перевіряю оновлення…",
            ["update.latest"] = "У вас найновіша версія",
            ["update.available"] = "Доступна версія {0}",
            ["update.downloading"] = "Завантажую оновлення",
            ["update.restarting"] = "Встановлюю і перезапускаю…",
            ["update.notInstalled"] = "Оновлення працюють лише у встановленій версії (Setup)",
            ["update.noSource"] = "Джерело оновлень ще не налаштоване",
            ["update.failed"] = "Не вдалося оновитися",
            ["board.screen"] = "Екран",
            ["board.sh1106"] = "1.3″ SH1106",
            ["board.ssd1306"] = "0.96″ SSD1306",
            ["device.none"] = "Плату не підключено",
            ["device.connect"] = "Підключити плату",
            ["anim.aqua"] = "Акваріум",
            ["anim.checker"] = "Шахівниця",
            ["anim.ripple"] = "Хвиля",
            ["anim.bounce"] = "Відскок",
            ["anim.user"] = "Ваша анімація",
            ["meta.frames"] = "кадрів",
            ["meta.scene"] = "сцена, рух рахує плата",
            ["meta.seconds"] = "с",

            ["device.connected"] = "Плата на зв'язку",
            ["connect.title"] = "Підключення плати",
            ["connect.hint"] = "Підключи плату по USB і натисни «Знайти плату» — ми знайдемо саме нашу плату за її відповіддю.",
            ["connect.search"] = "Знайти плату",
            ["connect.searching"] = "Шукаю плату...",
            ["connect.notfound.short"] = "Плату не знайдено",
            ["connect.notfound.hint"] = "Перевір кабель і драйвер (CH340/CP2102), а також що порт не зайнятий іншою програмою.",
            ["connect.found"] = "Плату знайдено",
            ["connect.found.hint"] = "Плата на зв'язку. Далі — прошивка на актуальну версію.",
            ["connect.flash"] = "Прошити плату",
            ["connect.confirm.title"] = "Прошити плату?",
            ["connect.confirm.text"] = "Поточна прошивка буде замінена, плата перезавантажиться. Це займе кілька секунд.",
            ["connect.confirm.yes"] = "Так, прошити",
            ["connect.confirm.no"] = "Скасувати",
            ["connect.flashing"] = "Прошиваю...",
            ["connect.verifying"] = "Перевіряю плату...",
            ["connect.verify.failed"] = "Плата не відповіла після прошивки. Спробуй ще раз або перевір кабель.",
            ["connect.done"] = "Прошито",
            ["connect.done.hint"] = "Прошивка на платі. Далі — налаштування Wi-Fi.",
            ["connect.error"] = "Помилка",
            ["connect.firmware.missing"] = "У застосунку немає прошивки (Resources/firmware)",
            ["connect.esptool.missing"] = "esptool не знайдено — поклади tools/esptool.exe біля застосунку",
            ["connect.esptool.ready"] = "esptool знайдено",
            ["connect.back"] = "До каталогу",

            ["connect.wifi.title"] = "Налаштування Wi-Fi",
            ["connect.wifi.scanning"] = "Сканую мережі з плати...",
            ["connect.wifi.choose"] = "Вибери свою мережу",
            ["connect.wifi.empty"] = "Мереж не знайдено. Спробуй сканувати ще.",
            ["connect.wifi.password"] = "Пароль",
            ["connect.wifi.connect"] = "Підключити",
            ["connect.wifi.rescan"] = "Сканувати ще",
            ["connect.wifi.connecting"] = "Підключаю плату до Wi-Fi...",
            ["connect.wifi.failed"] = "Не вдалося підключитися: невірний пароль або мережа далеко.",
            ["connect.wifi.err.nossid"] = "Мережу не знайдено. Перевір, чи вона в зоні дії, і скануй ще раз.",
            ["connect.wifi.err.failed"] = "Плата не змогла підключитися до цієї мережі. Спробуй ще раз.",
            ["connect.wifi.err.password"] = "Невірний пароль до цієї мережі.",
            ["connect.wifi.err.timeout"] = "Плата не встигла підключитися. Спробуй ще раз.",
            ["connect.wifi.err.silent"] = "Плата не відповіла по USB. Перевір кабель.",
            ["connect.wifi.pairfailed"] = "Підключились, але прив'язка не вдалася. Спробуй ще.",
            ["connect.wifi.done"] = "Плата онлайн і прив'язана до цього ПК",
            ["connect.wifi.ip"] = "IP-адреса",
            ["connect.wifi.key"] = "Ключ пристрою",
            ["connect.wifi.ready"] = "Тепер застосунок може надсилати анімації по Wi-Fi.",
            ["connect.finish"] = "До каталогу",
            ["connect.verify.pending"] = "Перевіряю доступ до плати...",
            ["connect.upToDate"] = "Прошивка актуальна",
            ["connect.upToDate.hint"] = "На платі вже найновіша прошивка — перепрошивати не потрібно.",
            ["connect.continueWifi"] = "Далі до Wi-Fi",
            ["connect.reflash"] = "Перешити примусово",
            ["connect.verify.ok"] = "Плата захищена: надсилати може лише цей комп'ютер",
            ["connect.verify.bad"] = "Перевірка прив'язки не вдалася: плата прийняла запит без ключа. Спробуй налаштувати ще раз.",

            ["catalog.detail.send"] = "Відправити на плату",
            ["catalog.send.checking"] = "Перевіряю плату...",
            ["catalog.send.noDevice"] = "Немає прив'язаної плати — спочатку підключи",
            ["catalog.send.offline"] = "Плата недоступна",
            ["catalog.send.soon"] = "Плата онлайн. Передача кадрів — наступним кроком.",
            ["catalog.send.uploading"] = "Завантажую анімацію...",
            ["catalog.send.done"] = "Анімацію надіслано на плату",
            ["catalog.send.scene"] = "Сцена працює на платі",
            ["catalog.send.failed"] = "Не вдалося надіслати",
            ["catalog.history"] = "ІСТОРІЯ ЗАВАНТАЖЕНЬ",
            ["catalog.history.empty"] = "Ще нічого не надсилали",
        },
    };

    private string _lang;

    private Loc()
    {
        _lang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "uk" ? "uk" : "en";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Lang => _lang;

    public bool IsEnglish => _lang == "en";

    public bool IsUkrainian => _lang == "uk";

    public string this[string key]
    {
        get
        {
            if (Strings.TryGetValue(_lang, out var table) && table.TryGetValue(key, out var value))
                return value;
            if (Strings["en"].TryGetValue(key, out var fallback))
                return fallback;
            return key;
        }
    }

    public void SetLang(string lang)
    {
        if (!Strings.ContainsKey(lang) || lang == _lang) return;
        _lang = lang;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEnglish)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsUkrainian)));
    }
}
