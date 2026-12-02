using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using AquaDeck.App.Dev;
using AquaDeck.App.Localization;
using AquaDeck.App.Update;
using AquaDeck.App.ViewModels;
using AquaDeck.App.Rendering;
using AquaDeck.App.Views;
using AquaDeck.Core.Aqa;
using AquaDeck.Core.Catalog;
using AquaDeck.Core.Creator;
using AquaDeck.Core.Devices;
using AquaDeck.Core.Drawing;
using AquaDeck.Core.Flashing;
using AquaDeck.Core.Net;
using Velopack;

namespace AquaDeck.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        // Velopack: обробляє службові аргументи інсталятора/апдейтера (-veloapp-*) і завершує
        // процес, якщо це не звичайний запуск. Має бути найпершим, до будь-якого UI.
        VelopackApp.Build().Run();

        base.OnStartup(e);

        // прев'ю рибки в каталозі малюємо справжнім шрифтом, як на платі
        FontPreviewPainter.Install();

        int langIndex = Array.IndexOf(e.Args, "--lang");
        if (langIndex >= 0 && langIndex + 1 < e.Args.Length)
        {
            Loc.I.SetLang(e.Args[langIndex + 1]);
        }

        // Дамп кадрів анімації в PNG-смугу: --frames <індекс> <файл>
        int framesIndex = Array.IndexOf(e.Args, "--frames");
        if (framesIndex >= 0 && framesIndex + 2 < e.Args.Length)
        {
            DumpFrames(int.Parse(e.Args[framesIndex + 1]), e.Args[framesIndex + 2]);
            Shutdown(0);
            return;
        }

        // Вимірювання частоти прев'ю у вікні: --fps-test <файл звіту>
        int fpsIndex = Array.IndexOf(e.Args, "--fps-test");
        if (fpsIndex >= 0 && fpsIndex + 1 < e.Args.Length)
        {
            await RunFpsTestAsync(e.Args[fpsIndex + 1]);
            Shutdown(0);
            return;
        }

        // Живий прогін усього шляху справжніми сервісами (без кліків):
        //   --live-test <ssid> <пароль> <файл звіту>
        int liveIndex = Array.IndexOf(e.Args, "--live-test");
        if (liveIndex >= 0 && liveIndex + 3 < e.Args.Length)
        {
            await RunLiveTestAsync(e.Args[liveIndex + 1], e.Args[liveIndex + 2], e.Args[liveIndex + 3]);
            Shutdown(0);
            return;
        }

        // Автотест майстра WiFi із підробленою платою: пише звіт і виходить.
        int flowIndex = Array.IndexOf(e.Args, "--flow-test");
        if (flowIndex >= 0 && flowIndex + 1 < e.Args.Length)
        {
            await RunFlowTestAsync(e.Args[flowIndex + 1]);
            Shutdown(0);
            return;
        }

        // Перевірка петлі та розміру блоба: --loop-check <файл звіту>
        int loopIndex = Array.IndexOf(e.Args, "--loop-check");
        if (loopIndex >= 0 && loopIndex + 1 < e.Args.Length)
        {
            RunLoopCheck(e.Args[loopIndex + 1]);
            Shutdown(0);
            return;
        }

        // Лише відправлення картки (перевірка адресації та заливки):
        //   --send <індекс> <файл звіту>
        int sendIndex = Array.IndexOf(e.Args, "--send");
        if (sendIndex >= 0 && sendIndex + 2 < e.Args.Length)
        {
            await RunSendAsync(int.Parse(e.Args[sendIndex + 1]), e.Args[sendIndex + 2]);
            Shutdown(0);
            return;
        }

        // Жива перевірка без перепрошивання й переприв'язки: --board-report <файл звіту>
        int reportIndex = Array.IndexOf(e.Args, "--board-report");
        if (reportIndex >= 0 && reportIndex + 1 < e.Args.Length)
        {
            await RunBoardReportAsync(e.Args[reportIndex + 1]);
            Shutdown(0);
            return;
        }

        // Перевірка оновлень без вікна: --update-check <файл звіту>
        int updateCheckIndex = Array.IndexOf(e.Args, "--update-check");
        if (updateCheckIndex >= 0 && updateCheckIndex + 1 < e.Args.Length)
        {
            await RunUpdateCheckAsync(e.Args[updateCheckIndex + 1]);
            Shutdown(0);
            return;
        }

        // Оновитися й перезапуститися без вікна: --update-apply <файл звіту>
        int updateApplyIndex = Array.IndexOf(e.Args, "--update-apply");
        if (updateApplyIndex >= 0 && updateApplyIndex + 1 < e.Args.Length)
        {
            await RunUpdateApplyAsync(e.Args[updateApplyIndex + 1]);
            return;
        }

        // Перевірка креатора без вікна: --creator-test <файл звіту>
        int creatorIndex = Array.IndexOf(e.Args, "--creator-test");
        if (creatorIndex >= 0 && creatorIndex + 1 < e.Args.Length)
        {
            RunCreatorTest(e.Args[creatorIndex + 1]);
            Shutdown(0);
            return;
        }

        // Наскрізна перевірка креатора: малюнок → каталог → плата: --creator-e2e <файл звіту>
        int creatorE2E = Array.IndexOf(e.Args, "--creator-e2e");
        if (creatorE2E >= 0 && creatorE2E + 1 < e.Args.Length)
        {
            await RunCreatorE2EAsync(e.Args[creatorE2E + 1]);
            Shutdown(0);
            return;
        }

        // Перевірка контекстного меню кадрів: --context-probe <файл звіту>
        int contextIndex = Array.IndexOf(e.Args, "--context-probe");
        if (contextIndex >= 0 && contextIndex + 1 < e.Args.Length)
        {
            await RunContextProbeAsync(e.Args[contextIndex + 1]);
            Shutdown(0);
            return;
        }

        // Службовий режим: зібрати вікно й зберегти PNG, не показуючи його.
        int shotIndex = Array.IndexOf(e.Args, "--shot");
        if (shotIndex >= 0 && shotIndex + 1 < e.Args.Length)
        {
            await RenderShotAsync(e.Args[shotIndex + 1], e.Args);
            Shutdown(0);
            return;
        }

        new MainWindow().Show();
    }

    private static async Task RunFlowTestAsync(string reportPath)
    {
        var report = new List<string>();
        string storePath = Path.Combine(Path.GetTempPath(), "aquadeck-flow-test.json");
        if (File.Exists(storePath)) File.Delete(storePath);

        string flowLogPath = Path.Combine(Path.GetTempPath(), "aquadeck-flow-pairing.log");
        if (File.Exists(flowLogPath)) File.Delete(flowLogPath);

        var fake = new FakeBoardSession();
        var store = new DeviceStore(storePath);
        var viewModel = new ConnectViewModel(
            store: store,
            boardFinder: () => new BoardInfo("COM4", "2.0.0", FakeBoardSession.Mac),
            portProbe: port => new BoardInfo(port, "2.0.0", FakeBoardSession.Mac),
            sessionFactory: _ => fake,
            pairingChecker: (ip, key) => Task.FromResult(
                new PairCheck(200, 403, 403, "fw=2.0.0 mac=" + FakeBoardSession.Mac)),
            pairingLogPath: flowLogPath);

        viewModel.ApplyDemoState("found");
        report.Add($"крок 1, плату знайдено: {viewModel.CurrentStage}");

        viewModel.ScanWifiCommand.Execute(null);
        await WaitForAsync(() => viewModel.CurrentStage == ConnectViewModel.Stage.WifiChoice, 3000);
        report.Add($"крок 2, скан: {viewModel.CurrentStage}, мереж {viewModel.Networks.Count}, " +
                   $"обрано {viewModel.SelectedNetwork?.Ssid}");

        viewModel.SelectedNetwork = viewModel.Networks.First(n => n.Ssid == "TestHome");
        report.Add($"крок 3, пароль порожній -> CanConnect={viewModel.CanConnect}");
        viewModel.Password = "secret123";
        report.Add($"крок 3, пароль введено -> CanConnect={viewModel.CanConnect}");

        viewModel.ConnectWifiCommand.Execute(null);
        await WaitForAsync(
            () => viewModel.CurrentStage is ConnectViewModel.Stage.WifiDone or ConnectViewModel.Stage.WifiChoice,
            5000);
        report.Add($"крок 4, підключення: {viewModel.CurrentStage}, ip={viewModel.IpAddress}, key={viewModel.KeyPreview}");

        DeviceRecord? record = store.Load();
        report.Add(record is null
            ? "device.json: НЕМАЄ (погано)"
            : $"device.json: mac={record.Mac} ip={record.Ip} ssid={record.Ssid} fw={record.Firmware} keyLen={record.Key.Length}");

        report.Add($"самоперевірка на екрані: {viewModel.VerifyText} (ok={viewModel.VerifyOk})");

        report.Add(fake.PairedKey is null
            ? "плата ключ не отримала (погано)"
            : fake.PairedKey == record?.Key
                ? "ключ на платі збігається зі збереженим"
                : "ключ на платі НЕ збігається зі збереженим");

        if (File.Exists(flowLogPath))
        {
            report.Add("лог прив'язки: " + File.ReadAllText(flowLogPath).Trim());
        }

        bool pass = viewModel.CurrentStage == ConnectViewModel.Stage.WifiDone
                    && record is not null
                    && record.Ip == FakeBoardSession.Ip
                    && record.Ssid == "TestHome"
                    && fake.PairedKey == record.Key
                    && record.Key.Length == 32;

        // другий сценарій: невірний пароль — маємо лишитися на списку з помилкою
        var fakeFail = new FakeBoardSession(failConnect: true);
        var storeFail = new DeviceStore(storePath + ".fail");
        var vmFail = new ConnectViewModel(
            store: storeFail,
            boardFinder: () => new BoardInfo("COM4", "2.0.0", FakeBoardSession.Mac),
            portProbe: port => new BoardInfo(port, "2.0.0", FakeBoardSession.Mac),
            sessionFactory: _ => fakeFail);

        vmFail.ApplyDemoState("found");
        vmFail.ScanWifiCommand.Execute(null);
        await WaitForAsync(() => vmFail.CurrentStage == ConnectViewModel.Stage.WifiChoice, 3000);
        vmFail.SelectedNetwork = vmFail.Networks.First();
        vmFail.Password = "wrong";
        vmFail.ConnectWifiCommand.Execute(null);
        await WaitForAsync(() => vmFail.CurrentStage == ConnectViewModel.Stage.WifiChoice && vmFail.HasWifiError, 5000);
        report.Add($"крок 5, невірний пароль: {vmFail.CurrentStage}, помилку показано={vmFail.HasWifiError}, " +
                   $"device.json створено={File.Exists(storePath + ".fail")}");

        bool failPass = vmFail.CurrentStage == ConnectViewModel.Stage.WifiChoice
                        && vmFail.HasWifiError
                        && !File.Exists(storePath + ".fail");

        report.Add($"підсумок основного сценарію: {(pass ? "PASS" : "FAIL")}");
        report.Add($"підсумок сценарію з помилкою: {(failPass ? "PASS" : "FAIL")}");

        File.WriteAllLines(reportPath, report);
    }

    private static async Task RunLiveTestAsync(string ssid, string password, string reportPath)
    {
        var report = new List<string>();
        var viewModel = new ConnectViewModel();

        report.Add("шукаю плату...");
        viewModel.StartSearch();
        await WaitForAsync(() => viewModel.CurrentStage is ConnectViewModel.Stage.Found
                                 or ConnectViewModel.Stage.NotFound, 20000);
        report.Add($"плата: {viewModel.BoardTitle} | {viewModel.BoardDetails}");
        report.Add($"прошивка в застосунку: {viewModel.FirmwareVersion}, актуальна: {viewModel.IsFirmwareLatest}");

        if (viewModel.IsFirmwareLatest)
        {
            report.Add("версія збігається — прошивку пропускаємо, йдемо одразу до Wi-Fi");
        }

        viewModel.ContinueCommand.Execute(null);
        await WaitForAsync(() => viewModel.CurrentStage == ConnectViewModel.Stage.WifiChoice, 25000);
        report.Add($"скан: {viewModel.Networks.Count} мереж: " +
                   string.Join(", ", viewModel.Networks.Take(5).Select(n => n.Ssid)));

        WifiNetwork? target = viewModel.Networks.FirstOrDefault(n => n.Ssid == ssid);
        if (target is null)
        {
            report.Add($"мережу {ssid} не знайдено — стоп");
            File.WriteAllLines(reportPath, report);
            return;
        }

        viewModel.SelectedNetwork = target;
        viewModel.Password = password;
        report.Add($"обрано {target.Ssid} ({target.Rssi} dBm), CanConnect={viewModel.CanConnect}");

        viewModel.ConnectWifiCommand.Execute(null);
        await WaitForAsync(() => viewModel.CurrentStage is ConnectViewModel.Stage.WifiDone
                                 or ConnectViewModel.Stage.WifiChoice, 45000);
        // чекаємо, поки застосунок сам перевірить доступ по HTTP (200/403)
        await WaitForAsync(
            () => viewModel.VerifyOk
                  || (viewModel.VerifyText.Length > 0
                      && viewModel.VerifyText != Loc.I["connect.verify.pending"]),
            15000);
        report.Add($"підсумок: {viewModel.CurrentStage}, ip={viewModel.IpAddress}, key={viewModel.KeyPreview}");
        report.Add($"самоперевірка: {viewModel.VerifyText} (ok={viewModel.VerifyOk})");
        if (viewModel.HasWifiError) report.Add($"помилка Wi-Fi: {viewModel.WifiError}");

        DeviceRecord? record = new DeviceStore().Load();
        report.Add(record is null
            ? "device.json: НЕМАЄ"
            : $"device.json: mac={record.Mac} ip={record.Ip} ssid={record.Ssid} fw={record.Firmware} keyLen={record.Key.Length}");

        bool pass = viewModel.CurrentStage == ConnectViewModel.Stage.WifiDone
                    && viewModel.VerifyOk
                    && record is not null
                    && record.Ip == viewModel.IpAddress;
        var catalog = new MainViewModel();
        AnimationCardViewModel card = catalog.Animations[0];   // акваріум: найдовший кліп, 150 кадрів
        catalog.SendCommand.Execute(card);
        await WaitForAsync(
            () => card.HasSendStatus
                  && card.SendStatus != Loc.I["catalog.send.checking"]
                  && card.SendStatus != Loc.I["catalog.send.uploading"],
            60000);
        report.Add($"кнопка «надіслати»: {card.SendStatus} (помилка={card.SendFailed})");

        report.Add($"підсумок: {(pass ? "PASS" : "FAIL")}");
        File.WriteAllLines(reportPath, report);
    }

    /// <summary>Збирає кадри анімації в одну картинку — видно, як вона виглядає на платі.</summary>
    private static void DumpFrames(int animationIndex, string path)
    {
        IReadOnlyList<AquaDeck.Core.Models.AnimationInfo> all = AquaDeck.Core.Demo.DemoLibrary.CreateAll();
        if (animationIndex < 0 || animationIndex >= all.Count) return;

        AquaDeck.Core.Models.AnimationInfo animation = all[animationIndex];
        const int count = 8;
        int scale = 3;
        const int w = 128;
        const int h = 64;

        // у сцени кадрів немає — прокручуємо фізику й знімаємо раз на секунду
        var frames = new List<byte[]>(count);
        if (animation.IsScene)
        {
            AquaDeck.Core.Scenes.SceneSimulator? sim = AquaDeck.Core.Scenes.SceneSimulator.Create(animation.SceneId);
            if (sim is null) return;

            var canvas = new AquaDeck.Core.Drawing.MonoCanvas();
            float t = 0f;
            for (int i = 0; i < count; i++)
            {
                for (int step = 0; step < 30; step++)
                {
                    canvas.Clear();
                    sim.Draw(canvas, t, 1f / 30f);
                    t += 1f / 30f;
                }
                frames.Add(canvas.ToBytes());
            }
        }
        else
        {
            for (int i = 0; i < count; i++)
            {
                frames.Add(animation.Frames[i * animation.Frames.Count / count]);
            }
        }

        var bitmap = new RenderTargetBitmap(w * count * scale, h * scale, 96, 96, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, w * count * scale, h * scale));
            for (int i = 0; i < frames.Count; i++)
            {
                var source = FrameBitmap.Create();
                FrameBitmap.Write(source, frames[i], new byte[FrameBitmap.PixelBytes]);
                dc.DrawImage(source, new Rect(i * w * scale, 0, w * scale, h * scale));
            }
        }

        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    /// <summary>
    /// Перевірка живої плати без побічних ефектів: яка прошивка на платі та в застосунку,
    /// чи відповідає вона по HTTP з ключем із device.json. Нічого не прошиває й не прив'язує.
    /// </summary>
    private static async Task RunBoardReportAsync(string reportPath)
    {
        var report = new List<string>();

        BoardInfo? board = await Task.Run(() => BoardLink.FindBoard());
        if (board is null)
        {
            report.Add("плату по USB не знайдено");
            File.WriteAllLines(reportPath, report);
            return;
        }

        report.Add($"плата: {board.Port} · fw {board.Firmware} · {board.Mac}");

        DeviceRecord? record = new DeviceStore().Load();
        BoardProfile profile = BoardProfiles.ById(record?.Profile);
        report.Add($"профіль: {profile.Id} ({profile.Display})");

        FirmwareBundle? bundle = FirmwareBundle.Load(profile.FirmwareFolder);
        if (bundle is null)
        {
            report.Add($"прошивка в застосунку: немає Resources/firmware/{profile.FirmwareFolder}");
        }
        else
        {
            bool latest = FirmwareVersion.IsAtLeast(board.Firmware, bundle.Version);
            report.Add($"у застосунку: deck {bundle.Version}; на платі {board.Firmware} → " +
                       (latest ? "актуальна" : "старіша, потрібне прошивання"));
        }

        if (record is null)
        {
            report.Add("device.json: немає — плату не прив'язано до цього ПК");
            File.WriteAllLines(reportPath, report);
            return;
        }

        string? host = await DeviceAddress.ResolveAsync(record, line => report.Add("  " + line));
        if (host is null)
        {
            report.Add("по HTTP плата не відповідає на жодній адресі");
            File.WriteAllLines(reportPath, report);
            return;
        }

        using var http = new DeviceHttp();
        bool ok = await http.PingAsync(host, record.Key);
        report.Add($"HTTP /api/info з ключем: {(ok ? "200" : "не 200")}");

        File.WriteAllLines(reportPath, report);
    }

    /// <summary>
    /// Перевірка оновлення без вікна — той самий код, що й кнопка в сайдбарі.
    /// Нічого не встановлює, лише пише, що є на джерелі.
    /// </summary>
    private static async Task RunUpdateCheckAsync(string reportPath)
    {
        var report = new List<string>();
        string? source = AppUpdater.ResolveSource();
        report.Add($"джерело: {source ?? "не налаштоване"}");

        if (source is null)
        {
            File.WriteAllLines(reportPath, report);
            return;
        }

        var updater = new AppUpdater(source);
        report.Add($"встановлено: {updater.IsInstalled}, поточна версія: {updater.CurrentVersion}");
        if (!updater.IsInstalled)
        {
            File.WriteAllLines(reportPath, report);
            return;
        }

        try
        {
            UpdateInfo? update = await updater.CheckAsync();
            report.Add(update is null
                ? "оновлень немає"
                : $"доступне оновлення: {update.TargetFullRelease.Version}");
        }
        catch (Exception exception)
        {
            report.Add($"помилка перевірки: {exception.Message}");
        }

        File.WriteAllLines(reportPath, report);
    }

    /// <summary>
    /// Оновитися й перезапуститися без вікна (перевірка ланцюжка оновлення).
    /// Після ApplyAndRestart процес завершується, далі працює апдейтер Velopack.
    /// </summary>
    private static async Task RunUpdateApplyAsync(string reportPath)
    {
        var report = new List<string>();
        string? source = AppUpdater.ResolveSource();
        if (source is null)
        {
            File.WriteAllLines(reportPath, new[] { "джерело оновлень не налаштоване" });
            Current.Shutdown(0);
            return;
        }

        var updater = new AppUpdater(source);
        report.Add($"поточна версія: {updater.CurrentVersion}");

        UpdateInfo? update;
        try
        {
            update = await updater.CheckAsync();
        }
        catch (Exception exception)
        {
            File.WriteAllLines(reportPath, report.Append($"помилка перевірки: {exception.Message}"));
            Current.Shutdown(0);
            return;
        }

        if (update is null)
        {
            File.WriteAllLines(reportPath, report.Append("оновлень немає"));
            Current.Shutdown(0);
            return;
        }

        int lastReported = -1;
        var gate = new object();
        await updater.DownloadAsync(update, percent =>
        {
            lock (gate)
            {
                if (percent / 10 == lastReported / 10) return;
                lastReported = percent;
                report.Add($"завантажено {percent} %");
            }
        });

        report.Add($"застосовую {update.TargetFullRelease.Version}");
        File.WriteAllLines(reportPath, report);
        updater.ApplyAndRestart(update);
    }

    /// <summary>
    /// Перевірка креатора без вікна: малюємо, додаємо кадри, кодуємо AQD1, розбираємо назад,
    /// зберігаємо в каталог і читаємо його звідти. Кінець звіту — PASS/FAIL.
    /// </summary>
    private static void RunCreatorTest(string reportPath)
    {
        var report = new List<string>();
        var document = new CreatorDocument { FrameMs = 40 };

        PixelOps.Line(document.Active, 0, 0, 127, 63, 1, false);
        TextFont.Draw(MonoCanvas.Wrap(document.Active), "AQ1", 4, 4);
        PixelOps.Ellipse(document.Active, 40, 20, 80, 50, 1, false);
        PixelOps.FloodFill(document.Active, 60, 35, false);
        report.Add($"кадр 1: зафарбовано {CountPixels(document.Active)} пікселів");

        document.Copy();
        PixelOps.Stamp(document.Active, 64, 32, 4, false);
        document.Add();
        PixelOps.Rectangle(document.Active, 10, 10, 100, 50, 2, false);
        document.Select(0);
        report.Add($"кадрів: {document.Count}, активний: {document.ActiveIndex + 1}");

        // undo: знімок → зіпсували → відновили
        CreatorDocument.Snapshot snapshot = document.Capture();
        int before = CountPixels(document.Active);
        document.ClearActive();
        document.Restore(snapshot);
        bool undoOk = CountPixels(document.Active) == before;
        report.Add($"undo: {before} → 0 → {CountPixels(document.Active)} ({(undoOk ? "ок" : "зламано")})");

        byte[] blob = document.ToBlob();
        DecodedAnimation decoded = AnimationBlob.Decode(blob);
        bool framesMatch = decoded.Frames.Count == document.Count;
        bool pixelsMatch = framesMatch;
        for (int i = 0; i < decoded.Frames.Count && pixelsMatch; i++)
        {
            pixelsMatch = decoded.Frames[i].AsSpan().SequenceEqual(document.Frames[i]);
        }

        report.Add($"блоб: {blob.Length} байт, кадрів {decoded.Frames.Count}, " +
                   $"{decoded.Width}x{decoded.Height}, {decoded.DurationMs} мс");
        report.Add($"кадри після RLE збігаються: {(pixelsMatch ? "так" : "НІ")}");

        // порожній кадр: 12 байт заголовка + 2 довжини + 8 RLE-пар = 30; більше — щось не так
        byte[] blank = AnimationBlob.Encode(new[] { new byte[MonoCanvas.ByteSize] }, 128, 64, 33);
        report.Add($"порожній кадр: блоб {blank.Length} байт (очікується 30)");

        // каталог: зберегти й прочитати назад
        string dir = Path.Combine(Path.GetTempPath(), "aquadeck-catalog-test");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);

        var store = new CatalogStore(dir);
        CatalogEntry entry = store.Save("Тест креатора", blob, document.Count, document.FrameMs);
        IReadOnlyList<CatalogItem> loaded = store.Load();
        bool catalogOk = loaded.Count == 1
                         && loaded[0].Entry.Title == "Тест креатора"
                         && loaded[0].Frames.Count == document.Count
                         && File.Exists(Path.Combine(dir, entry.File));
        report.Add($"каталог: файл {entry.File}, записів {loaded.Count}, " +
                   $"кадрів {loaded.FirstOrDefault()?.Frames.Count ?? 0} ({(catalogOk ? "ок" : "зламано")})");

        bool pass = pixelsMatch && undoOk && catalogOk && blank.Length == 30
                    && document.Count == 3;

        // текст: латиниця, цифри, знаки — те, що користувач набирає з клавіатури
        var textFrame = new byte[MonoCanvas.ByteSize];
        TextFont.Draw(MonoCanvas.Wrap(textFrame), "Hello, 42!", 2, 2);
        int textPixels = CountPixels(textFrame);
        report.Add($"текст «Hello, 42!»: {textPixels} пікселів, ширина {TextFont.Measure("Hello, 42!")} px");
        pass &= textPixels is > 40 and < 400;

        // перестановка кадрів: перший із пікселем зсуваємо в кінець
        var order = new CreatorDocument();
        order.Add();
        order.Add();
        PixelOps.Stamp(order.Frames[0], 5, 5, 1, false);
        order.Move(0, 2);
        bool moved = order.ActiveIndex == 2;
        bool markMoved = CountPixels(order.Frames[2]) == 1 && CountPixels(order.Frames[0]) == 0;
        report.Add($"перестановка кадрів: активний {order.ActiveIndex + 1}/{order.Count}, " +
                   $"мітка переїхала: {(markMoved ? "так" : "НІ")}");
        pass &= moved && markMoved;

        // права кнопка: копія області в наступний кадр (поточний лишається) + «в руці»
        var viewModel = new CreatorViewModel(new CatalogStore(Path.Combine(dir, "vm")));
        PixelOps.Stamp(viewModel.CanvasFrame, 10, 10, 4, false);
        int stampPixels = CountPixels(viewModel.CanvasFrame);

        viewModel.BeginStroke(8, 8, MouseButton.Right);
        viewModel.ContinueStroke(16, 16);
        viewModel.EndStroke();

        bool copyOk = viewModel.Document.Count == 2
                      && CountPixels(viewModel.Document.Frames[0]) == stampPixels
                      && CountPixels(viewModel.Document.Frames[1]) == stampPixels
                      && viewModel.Document.ActiveIndex == 1
                      && viewModel.HasFloatingSelection;
        report.Add($"копія області: кадр 1 → {CountPixels(viewModel.Document.Frames[0])} px, " +
                   $"кадр 2 → {CountPixels(viewModel.Document.Frames[1])} px, активний " +
                   $"{viewModel.Document.ActiveIndex + 1}, у руці: {viewModel.HasFloatingSelection} " +
                   $"({(copyOk ? "ок" : "зламано")})");
        pass &= copyOk;

        // стрілки рухають виділене, а не кадри
        viewModel.NudgeSelection(5, 3);
        MonoCanvas shifted = MonoCanvas.Wrap(viewModel.Document.Frames[1]);
        bool nudgeOk = shifted.Get(15, 13) && !shifted.Get(10, 10);
        report.Add($"зсув виділеного на 5,3: {(nudgeOk ? "ок" : "зламано")}");
        pass &= nudgeOk;

        viewModel.CommitFloating();
        pass &= !viewModel.HasFloatingSelection;

        // генератор руху: 5 кадрів із кроком 3 → додає 4
        viewModel.MotionDx = 3;
        viewModel.MotionDy = 0;
        viewModel.MotionFrames = 5;
        viewModel.MotionBounce = false;
        int beforeMotion = viewModel.Document.Count;
        viewModel.GenerateMotion();
        bool motionOk = viewModel.Document.Count == beforeMotion + 4;
        report.Add($"генератор руху: кадрів {beforeMotion} → {viewModel.Document.Count} " +
                   $"({(motionOk ? "ок" : "зламано")}), фон не розмножується: " +
                   $"{CountPixels(viewModel.Document.Frames[^1])}");
        pass &= motionOk;

        // стрілки: вправо на останньому кадрі створює новий, вліво повертає
        int framesBefore = viewModel.Document.Count;
        viewModel.SelectFrame(framesBefore - 1);
        viewModel.NextFrame();
        bool nextOk = viewModel.Document.Count == framesBefore + 1
                      && viewModel.Document.ActiveIndex == framesBefore;
        viewModel.PreviousFrame();
        bool previousOk = viewModel.Document.ActiveIndex == framesBefore - 1;
        report.Add($"стрілки: кадрів {framesBefore} → {viewModel.Document.Count}, " +
                   $"вправо новий: {(nextOk ? "так" : "НІ")}, вліво: {(previousOk ? "так" : "НІ")}");
        pass &= nextOk && previousOk;

        report.Add(pass ? "ПІДСУМОК: PASS" : "ПІДСУМОК: FAIL");
        File.WriteAllLines(reportPath, report);
    }

    private static int CountPixels(byte[] frame)
    {
        int count = 0;
        foreach (byte value in frame) count += System.Numerics.BitOperations.PopCount(value);
        return count;
    }

    /// <summary>
    /// Наскрізний прогін: малюємо в моделі креатора, зберігаємо в тимчасовий каталог,
    /// відправляємо на плату й читаємо /api/info. Перевіряє саме той код, що й кнопки.
    /// </summary>
    private static async Task RunCreatorE2EAsync(string reportPath)
    {
        var report = new List<string>();
        string dir = Path.Combine(Path.GetTempPath(), "aquadeck-creator-e2e");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);

        var viewModel = new CreatorViewModel(new CatalogStore(dir))
        {
            Name = "Креатор E2E",
            Fps = 30,
        };

        // малюємо дві різні «картинки»: рамка + текст, потім копія зі зсунутою точкою
        TextFont.Draw(MonoCanvas.Wrap(viewModel.CanvasFrame), "AQ", 8, 8);
        PixelOps.Rectangle(viewModel.CanvasFrame, 2, 2, 125, 61, 1, false);
        viewModel.AddFrame();
        viewModel.CopyFrame();
        PixelOps.Stamp(viewModel.CanvasFrame, 64, 32, 3, false);
        report.Add($"кадрів у моделі: {viewModel.FrameCount}");

        await viewModel.SaveAsync();
        report.Add($"збереження: {viewModel.StatusText}");
        report.Add($"у каталозі файлів: {Directory.GetFiles(dir, "*.aqa").Length}");

        await viewModel.SendAsync();
        report.Add($"відправлення: {viewModel.StatusText}");

        DeviceRecord? device = new DeviceStore().Load();
        if (device is not null)
        {
            using var http = new DeviceHttp(TimeSpan.FromSeconds(20));
            (int status, string body) = await http.GetInfoAsync(device.Ip, device.Key);
            report.Add($"/api/info: {status} {body}");
            report.Add(status == 200 && body.Contains("playing=frames") ? "ПІДСУМОК: PASS" : "ПІДСУМОК: FAIL");
        }
        else
        {
            report.Add("device.json немає — плату не перевірити");
            report.Add("ПІДСУМОК: FAIL");
        }

        File.WriteAllLines(reportPath, report);
    }

    /// <summary>
    /// Перевіряє контекстне меню на мініатюрах кадрів: чи воно взагалі є, чи пункти
    /// прив'язані до команд і чи ці команди справді працюють (пересування/копія/видалення).
    /// </summary>
    private static async Task RunContextProbeAsync(string reportPath)
    {
        var report = new List<string>();
        var viewModel = new MainViewModel(DemoDevice()) { IsCreator = true };
        viewModel.Creator.LoadDemo();

        var view = new ShellView { DataContext = viewModel, Width = 1100, Height = 700 };
        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -8000,
            Top = 0,
            Width = 1100,
            Height = 700,
            Content = view,
        };

        window.Show();
        view.UpdateLayout();
        await Task.Delay(300);

        var list = FindDescendant<ItemsControl>(view, c => ReferenceEquals(c.ItemsSource, viewModel.Creator.Frames));
        if (list is null)
        {
            report.Add("таймлайн не знайдено");
            report.Add("ПІДСУМОК: FAIL");
            File.WriteAllLines(reportPath, report);
            return;
        }

        var presenter = list.ItemContainerGenerator.ContainerFromIndex(0) as ContentPresenter;
        Border? thumb = presenter is null
            ? null
            : FindDescendant<Border>(presenter, b => b.ContextMenu is not null);

        if (thumb?.ContextMenu is null)
        {
            report.Add("у мініатюри немає контекстного меню");
            report.Add("ПІДСУМОК: FAIL");
            File.WriteAllLines(reportPath, report);
            return;
        }

        ContextMenu menu = thumb.ContextMenu;
        menu.PlacementTarget = thumb;
        menu.IsOpen = true;
        menu.UpdateLayout();
        await Task.Delay(250);

        int bound = 0;
        var headers = new List<string>();

        foreach (object item in menu.Items)
        {
            if (item is not MenuItem menuItem) continue;
            bool ok = menuItem.Command is not null && menuItem.Command.CanExecute(menuItem.CommandParameter);
            if (ok) bound++;
            headers.Add($"{menuItem.Header} [{(ok ? "ок" : "НЕ ПРИВ'ЯЗАНО")}]");
        }

        report.Add($"пунктів меню: {headers.Count}, прив'язано: {bound}");
        report.Add("пункти: " + string.Join(", ", headers));

        int framesBefore = viewModel.Creator.Frames.Count;
        foreach (object item in menu.Items)
        {
            if (item is not MenuItem menuItem) continue;
            string header = menuItem.Header?.ToString() ?? string.Empty;
            if (!header.Contains("копія") && !header.Contains("copy")) continue;
            menuItem.Command?.Execute(menuItem.CommandParameter);
            break;
        }

        menu.IsOpen = false;
        report.Add($"кадрів до/після «копія»: {framesBefore} → {viewModel.Creator.Frames.Count}");
        report.Add(bound >= 5
                   && headers.All(h => !h.Contains("НЕ ПРИВ'ЯЗАНО"))
                   && viewModel.Creator.Frames.Count == framesBefore + 1
            ? "ПІДСУМОК: PASS"
            : "ПІДСУМОК: FAIL");

        File.WriteAllLines(reportPath, report);
        window.Close();
    }

    private static T? FindDescendant<T>(DependencyObject root, Func<T, bool>? predicate = null)
        where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T typed && (predicate is null || predicate(typed))) return typed;

            T? deeper = FindDescendant(child, predicate);
            if (deeper is not null) return deeper;
        }

        return null;
    }

    /// <summary>Запис про «плату» для макетів: вигадані IP, MAC і SSID.</summary>
    private static DeviceRecord DemoDevice() => new()
    {
        Mac = "A0B1C2D3E4F5",
        Port = "COM4",
        Ip = "192.168.1.57",
        Host = "192.168.1.57",
        Ssid = "HomeWiFi",
        Key = "8f3c2a1b6d4e5f60718293a4b5c6d7e8",
        Firmware = "2.2.3",
        PairedAt = new DateTime(2026, 12, 1, 20, 33, 0, DateTimeKind.Utc),
    };

    private static async Task RunFpsTestAsync(string reportPath)
    {
        var viewModel = new MainViewModel();
        viewModel.Animations[0].IsSelected = true;   // розкрита картка, як у користувача
        var report = new List<string>();

        // Міряємо в справжньому вікні (за краєм екрана): без вікна WPF не крутить рендер-цикл,
        // таймери квантуються системним кроком ~15 мс і цифри занижені.
        var view = new ShellView { DataContext = viewModel, Width = 1100, Height = 700 };
        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -8000,
            Top = 0,
            Width = 1100,
            Height = 700,
            Content = view,
        };

        window.Show();

        await Task.Delay(1000);
        int[] before = viewModel.Animations.Select(a => a.FrameCount).ToArray();
        int ticks = 0;
        var probe = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(10) };
        probe.Tick += (_, _) => ticks++;
        probe.Start();
        await Task.Delay(3000);
        probe.Stop();
        int[] after = viewModel.Animations.Select(a => a.FrameCount).ToArray();
        window.Close();

        report.Add($"диспетчер: {ticks} тиків за 3 с (очікували ~300 при кроці 10 мс)");
        for (int i = 0; i < viewModel.Animations.Count; i++)
        {
            double fps = (after[i] - before[i]) / 3.0;
            report.Add($"{viewModel.Animations[i].Title}: {fps:0.0} кадрів/с");
        }

        File.WriteAllLines(reportPath, report);
    }

    private static async Task WaitForAsync(Func<bool> condition, int timeoutMs)
    {
        int waited = 0;
        while (!condition() && waited < timeoutMs)
        {
            await Task.Delay(50);
            waited += 50;
        }
    }

    /// <summary>
    /// Перевірка петлі: анімація на платі крутиться по колу, тому стик «останній кадр →
    /// перший» не має вибиватися з решти переходів. Тут рахуємо, наскільки
    /// сусідні кадри різняться по пікселях, і порівнюємо стик із середнім.
    /// </summary>
    private static void RunLoopCheck(string reportPath)
    {
        var report = new List<string>();
        foreach (AquaDeck.Core.Models.AnimationInfo animation in AquaDeck.Core.Demo.DemoLibrary.CreateAll())
        {
            if (animation.IsScene)
            {
                report.Add($"{animation.TitleKey}: сцена — рух рахує код, петлі немає");
                continue;
            }

            var diffs = new List<int>();
            for (int i = 0; i < animation.Frames.Count; i++)
            {
                diffs.Add(CountDiff(animation.Frames[i], animation.Frames[(i + 1) % animation.Frames.Count]));
            }

            int seam = diffs[^1];
            double average = diffs.Take(diffs.Count - 1).DefaultIfEmpty(0).Average();
            int max = diffs.Max();
            bool smooth = animation.Frames.Count < 4 || seam <= average * 2 + 4;
            int blob = AquaDeck.Core.Aqa.AnimationBlob.Encode(animation).Length;

            report.Add($"{animation.TitleKey}: {animation.Frames.Count} кадрів по {animation.DurationsMs[0]} мс, " +
                       $"блоб {blob} байт; сусідні кадри різняться на ~{average:0.0} px, " +
                       $"стик петлі {seam} px (макс {max}) -> {(smooth ? "петля рівна" : "СТРИБОК НА СТИКУ")}");
        }

        File.WriteAllLines(reportPath, report);
    }

    private static int CountDiff(byte[] a, byte[] b)
    {
        int count = 0;
        for (int i = 0; i < a.Length; i++)
        {
            count += System.Numerics.BitOperations.PopCount((uint)(a[i] ^ b[i]));
        }

        return count;
    }

    /// <summary>
    /// Відправляє картку з каталогу й пише звіт — без вікна та майстра.
    /// Заодно друкує, за якою адресою знайшлася плата: так перевіряється перехід на mDNS.
    /// </summary>
    private static async Task RunSendAsync(int index, string reportPath)
    {
        var report = new List<string>();
        var catalog = new MainViewModel();
        AnimationCardViewModel card = catalog.Animations[Math.Clamp(index, 0, catalog.Animations.Count - 1)];
        report.Add($"картка: {card.TitleKey} ({card.Meta})");

        DeviceRecord? record = new DeviceStore().Load();
        if (record is null)
        {
            report.Add("device.json: НЕМАЄ");
            File.WriteAllLines(reportPath, report);
            return;
        }

        report.Add($"у записі: ip={record.Ip} host={record.Host}");

        string? host = await DeviceAddress.ResolveAsync(record, line => report.Add("  " + line));
        report.Add(host is null ? "адресу не знайдено: плата не на зв'язку" : $"робоча адреса: {host}");

        catalog.SendCommand.Execute(card);
        await WaitForAsync(
            () => card.HasSendStatus
                  && card.SendStatus != Loc.I["catalog.send.uploading"],
            60000);
        report.Add($"статус: {card.SendStatus} (помилка={card.SendFailed})");

        DeviceRecord? after = new DeviceStore().Load();
        report.Add(after is null
            ? "device.json після: НЕМАЄ"
            : $"device.json після: ip={after.Ip} host={after.Host}");

        File.WriteAllLines(reportPath, report);
    }

    private static async Task RenderShotAsync(string path, string[] args)
    {
        const int width = 1100;
        const int height = 700;

        // У знімках не повинно бути даних живої плати (IP, MAC): беремо нейтральний запис.
        var viewModel = new MainViewModel(DemoDevice());

        int sectionIndex = Array.IndexOf(args, "--section");
        if (sectionIndex >= 0 && sectionIndex + 1 < args.Length)
        {
            switch (args[sectionIndex + 1])
            {
                case "connect":
                    viewModel.IsConnect = true;

                    int demoIndex = Array.IndexOf(args, "--demo");
                    if (demoIndex >= 0 && demoIndex + 1 < args.Length)
                    {
                        viewModel.Connect.ApplyDemoState(args[demoIndex + 1]);
                    }
                    break;

                case "creator":
                    viewModel.IsCreator = true;
                    viewModel.Creator.LoadDemo();

                    int zoomIndex = Array.IndexOf(args, "--zoom");
                    if (zoomIndex >= 0 && zoomIndex + 1 < args.Length &&
                        int.TryParse(args[zoomIndex + 1], out int zoom))
                    {
                        viewModel.Creator.Zoom = Math.Clamp(zoom, 2, 10);
                    }
                    break;
            }
        }

        int expandedIndex = Array.IndexOf(args, "--expanded");
        if (expandedIndex >= 0)
        {
            int cardIndex = 0;
            if (expandedIndex + 1 < args.Length && int.TryParse(args[expandedIndex + 1], out int parsed))
            {
                cardIndex = Math.Clamp(parsed, 0, viewModel.Animations.Count - 1);
            }
            viewModel.Animations[cardIndex].IsSelected = true;
        }

        var view = new ShellView
        {
            DataContext = viewModel,
            Width = width,
            Height = height,
        };

        // Вікно за краєм екрана: без справжнього вікна WPF не крутить анімації, і знімок
        // ловив би картку недоробленою. Показали, дали дограти, зняли й закрили.
        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -8000,
            Top = 0,
            Width = width,
            Height = height,
            Content = view,
        };

        window.Show();
        await Task.Delay(600);

        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(view);
        window.Close();

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
