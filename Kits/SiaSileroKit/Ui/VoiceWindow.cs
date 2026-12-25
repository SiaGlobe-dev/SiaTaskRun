/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SiaSettingsKit;

namespace SiaSileroKit.Ui;

/// Окно «Голос» — единственный экран кита: что установлено, выбор голоса, громкость,
/// проверка, установка и журнал. Рисуется кодом на токенах кита настроек, чтобы
/// выглядеть родным в любой программе экосистемы.
public sealed class VoiceWindow : Window
{
    private readonly SileroKit _kit;
    private readonly UiSettings _ui;
    private Action<string>? _previousLog;

    private readonly TextBlock _verdict = new();
    private readonly StackPanel _checks = new();
    private readonly TextBlock _warnTwoPythons = new();
    private readonly TextBlock _installStatus = new();
    private readonly ComboBox _speaker = new();
    private readonly TextBlock _testResult = new();
    private readonly TextBox _journal = new();
    private readonly TextBlock _cacheText = new();
    private readonly TextBlock _paths = new();
    /// Ручной путь к Python: если автопоиск не нашёл, человек указывает сам.
    private readonly TextBox _pythonBox = new();
    private ScrollViewer? _scroll;
    /// Корень листа и блоки-карточки: держим их, чтобы пережимать и перекрашивать
    /// по настройкам «сплошной фон» без перерисовки всего окна.
    private StackPanel? _root;
    private readonly List<Border> _cards = new();

    private bool _busy;

    public VoiceWindow(SileroKit kit)
    {
        _kit = kit;
        _ui = SettingsKit.Current;

        Title = $"{_kit.Options.ProgramId} — голос";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowState = WindowState.Maximized;
        CanResize = false;
        CanMinimize = false;

        SettingsKit.ApplyToWindow(this, _ui);
        RefreshThemeResources();

        Content = Build();

        _previousLog = _kit.Log;
        _kit.Log = message =>
        {
            _previousLog?.Invoke(message);
            AddLine(message);
        };

        SettingsKit.Changed += OnSettingsChanged;
        Closed += (_, _) =>
        {
            SettingsKit.Changed -= OnSettingsChanged;
            _kit.Log = _previousLog;
        };

        Opened += async (_, _) =>
        {
            RefreshSpeakers();
            RefreshCache();
            await RunChecksAsync();
            ScrollToTop();
            // Раскладка досчитывается после первого кадра: повторяем прокрутку наверх,
            // иначе окно открывается «с середины» (фокус уводит вид к журналу).
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                ScrollToTop();
            };
            timer.Start();
        };
    }

    private double Fs => _ui.FontSize;
    private IBrush TextBrush => SettingsKit.Brush(_ui.TextColor, "#0F2340");
    private IBrush AccentBrush => SettingsKit.Brush(_ui.HeadingColor, "#1A56DB");
    private IBrush GoodBrush => SettingsKit.Brush("#0E7C3A", "#0E7C3A");
    private IBrush BadBrush => SettingsKit.Brush("#B42318", "#B42318");

    private void RefreshThemeResources()
    {
        // Сплошной фон из настроек: блоки растворяются в фоне и прижимаются друг к другу —
        // ровно так же, как на главном окне программы. Иначе звук живёт «в коробках».
        var solid = _ui.SolidBackground;
        Resources["CardLine"] = solid
            ? Brushes.Transparent
            : SettingsKit.Brush(_ui.CardBorderColor, "#D7E2F2");
        Resources["CardBorder"] = solid
            ? Brushes.Transparent
            : SettingsKit.Brush(_ui.CardBorderColor, "#D7E2F2");
        Resources["CardBg"] = solid ? Brushes.Transparent : SettingsKit.Brush("#FFFFFF", "#FFFFFF");
        ApplyCompactLook();
    }

    /// Блоки уже нарисованы — перекрашиваем и пережимаем их по текущим настройкам.
    private void ApplyCompactLook()
    {
        var solid = _ui.SolidBackground;
        if (_root is not null)
        {
            _root.Spacing = solid ? 2 : 14;
            _root.Margin = solid ? new Thickness(0) : new Thickness(18);
        }
        foreach (var card in _cards)
        {
            card.Background = ResourceBrush("CardBg", "#FFFFFF");
            card.BorderBrush = ResourceBrush("CardLine", "#D7E2F2");
            card.BorderThickness = new Thickness(solid ? 0 : Math.Clamp(_ui.CardBorderThickness, 0, 8));
        }
    }

    private void OnSettingsChanged(UiSettings changed)
    {
        Dispatcher.UIThread.Post(() =>
        {
            SettingsKit.ApplyToWindow(this, changed);
            RefreshThemeResources();
        });
    }

    // ---------------------------------------------------------------- разметка

    private Control Build()
    {
        var solid = _ui.SolidBackground;
        var root = new StackPanel
        {
            Spacing = solid ? 2 : 14,
            Margin = solid ? new Thickness(0) : new Thickness(18)
        };
        _root = root;

        root.Children.Add(BuildHeader());
        root.Children.Add(BuildWhatNeeded());
        root.Children.Add(BuildChecks());
        root.Children.Add(BuildVoice());
        root.Children.Add(BuildVolume());
        root.Children.Add(BuildJournal());
        root.Children.Add(BuildPaths());

        // Длинные строки читаются плохо: держим ширину листа, а не растягиваем на весь экран.
        var sheet = new Border
        {
            MaxWidth = 1180,
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = root
        };

        _scroll = new ScrollViewer
        {
            Padding = new Thickness(0, 0, 18, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = sheet
        };
        return _scroll;
    }

    /// Окно открывается сверху: иначе журнал забирает фокус и человек видит середину листа.
    private void ScrollToTop()
    {
        try
        {
            if (_scroll is null) return;
            _scroll.Offset = new Vector(0, 0);
        }
        catch { }
    }

    private Border Card(Control content, Thickness? padding = null)
    {
        var card = new Border
        {
            Background = ResourceBrush("CardBg", "#FFFFFF"),
            BorderBrush = ResourceBrush("CardLine", "#D7E2F2"),
            BorderThickness = new Thickness(_ui.SolidBackground ? 0 : Math.Clamp(_ui.CardBorderThickness, 0, 8)),
            CornerRadius = new CornerRadius(Math.Clamp(_ui.CardRadius, 0, 32)),
            Padding = _ui.SolidBackground ? new Thickness(6, 6) : padding ?? new Thickness(18, 16),
            Child = content
        };
        _cards.Add(card);
        return card;
    }

    private IBrush ResourceBrush(string key, string fallback) =>
        Resources.TryGetResource(key, null, out var value) && value is IBrush b
            ? b
            : SettingsKit.Brush(fallback, fallback);

    private TextBlock Text(string text, double size, FontWeight weight = FontWeight.Normal, IBrush? brush = null) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight,
        Foreground = brush ?? TextBrush,
        TextWrapping = TextWrapping.Wrap
    };

    private Button Btn(string text, string cls, Action click)
    {
        var b = new Button
        {
            Content = text,
            FontSize = Fs,
            FontWeight = FontWeight.Bold,
            Padding = new Thickness(18, 12),
            CornerRadius = new CornerRadius(10),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            Focusable = false
        };
        if (cls.Length > 0) b.Classes.Add(cls);
        b.Click += (_, _) => click();
        return b;
    }

    private Control BuildHeader()
    {
        var title = new StackPanel { Spacing = 2 };
        title.Children.Add(Text("Голос", Fs + 10, FontWeight.Black, AccentBrush));
        title.Children.Add(Text(
            $"Программа: {_kit.Options.ProgramId}. Озвучка Silero — локально, без облака и ключей.", Fs));

        var close = Btn("Закрыть", "primary", Close);
        close.HorizontalAlignment = HorizontalAlignment.Right;

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(title, 0);
        Grid.SetColumn(close, 1);
        row.Children.Add(title);
        row.Children.Add(close);

        return Card(row, new Thickness(18, 14));
    }

    private Control BuildWhatNeeded()
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Text("Что нужно, чтобы играло", Fs + 4, FontWeight.Black, AccentBrush));
        panel.Children.Add(Text(
            "Чтобы программа говорила, нужны три вещи: Python на компьютере, пакет голоса Silero в этом Python " +
            "и модель голоса (около 150 МБ). Модель скачивается сама при первой озвучке. " +
            "Интернет нужен только на установку — потом голос работает без сети.", Fs));
        return Card(panel);
    }

    private Control BuildChecks()
    {
        var panel = new StackPanel { Spacing = 12 };

        _verdict.FontSize = Fs + 4;
        _verdict.FontWeight = FontWeight.Black;
        _verdict.TextWrapping = TextWrapping.Wrap;
        _verdict.Foreground = TextBrush;
        _verdict.Text = "Проверяю…";
        panel.Children.Add(_verdict);

        _checks.Spacing = 10;
        panel.Children.Add(_checks);

        panel.Children.Add(BuildPythonPicker());

        _warnTwoPythons.FontSize = Fs;
        _warnTwoPythons.FontWeight = FontWeight.Bold;
        _warnTwoPythons.TextWrapping = TextWrapping.Wrap;
        _warnTwoPythons.Foreground = BadBrush;
        _warnTwoPythons.IsVisible = false;
        panel.Children.Add(_warnTwoPythons);

        _installStatus.FontSize = Fs;
        _installStatus.FontWeight = FontWeight.Bold;
        _installStatus.TextWrapping = TextWrapping.Wrap;
        _installStatus.Foreground = TextBrush;
        _installStatus.Text = "";
        panel.Children.Add(_installStatus);

        var again = Btn("Проверить снова", "soft", async () => await RunChecksAsync());
        panel.Children.Add(again);

        return Card(panel);
    }

    private Control BuildVoice()
    {
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(Text("Голос", Fs + 4, FontWeight.Black, AccentBrush));
        panel.Children.Add(Text("Каким голосом программа читает вслух. Выбор сразу запоминается.", Fs));

        _speaker.FontSize = Fs;
        _speaker.MinWidth = 260;
        _speaker.Padding = new Thickness(12, 8);
        _speaker.CornerRadius = new CornerRadius(10);
        _speaker.HorizontalAlignment = HorizontalAlignment.Left;
        _speaker.SelectionChanged += (_, _) =>
        {
            if (_speaker.SelectedItem is string s) _kit.Speaker = s;
        };
        panel.Children.Add(_speaker);

        var test = Btn("Проверить голос", "primary", async () =>
        {
            if (_busy) return;
            _busy = true;
            _testResult.Text = "Говорю… первая фраза может думать до минуты.";
            _testResult.Foreground = AccentBrush;
            try
            {
                _testResult.Text = await _kit.TestAsync();
                _testResult.Foreground = TextBrush;
            }
            finally
            {
                _busy = false;
            }
            await RunChecksAsync();
        });
        panel.Children.Add(test);

        _testResult.FontSize = Fs;
        _testResult.FontWeight = FontWeight.Bold;
        _testResult.TextWrapping = TextWrapping.Wrap;
        _testResult.Foreground = TextBrush;
        _testResult.Text = "";
        panel.Children.Add(_testResult);

        return Card(panel);
    }

    private Control BuildVolume()
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Text("Громкость озвучки", Fs + 4, FontWeight.Black, AccentBrush));

        var label = Text($"Громкость: {_kit.Volume}%", Fs, FontWeight.Bold);
        var slider = new Slider
        {
            Minimum = 0,
            Maximum = 100,
            Value = _kit.Volume,
            Height = 46,
            SmallChange = 5,
            LargeChange = 10
        };
        slider.Classes.Add("aged");
        slider.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty) return;
            _kit.Volume = (int)Math.Round(slider.Value);
            label.Text = $"Громкость: {_kit.Volume}%";
        };

        panel.Children.Add(label);
        panel.Children.Add(slider);
        return Card(panel);
    }

    private Control BuildJournal()
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Text("Журнал", Fs + 4, FontWeight.Black, AccentBrush));
        panel.Children.Add(Text("Текст можно выделить мышкой и скопировать (Ctrl+C).", Fs));

        _journal.Text = "";
        _journal.IsReadOnly = true;
        _journal.Focusable = false;          // журнал не должен забирать фокус при открытии окна
        _journal.AcceptsReturn = true;
        _journal.TextWrapping = TextWrapping.Wrap;
        _journal.FontFamily = new FontFamily("Consolas");
        _journal.FontSize = Math.Max(12, Fs - 4);
        _journal.Foreground = TextBrush;
        _journal.Background = SettingsKit.Brush("#F7FAFE", "#F7FAFE");
        _journal.BorderBrush = SettingsKit.Brush("#D7E2F2", "#D7E2F2");
        _journal.BorderThickness = new Thickness(1);
        _journal.CornerRadius = new CornerRadius(10);
        _journal.Padding = new Thickness(10);
        _journal.Height = 300;
        _journal.VerticalContentAlignment = VerticalAlignment.Top;
        ScrollViewer.SetVerticalScrollBarVisibility(_journal, ScrollBarVisibility.Auto);
        panel.Children.Add(_journal);

        var cacheRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        _cacheText.FontSize = Fs;
        _cacheText.FontWeight = FontWeight.Bold;
        _cacheText.Foreground = TextBrush;
        _cacheText.VerticalAlignment = VerticalAlignment.Center;
        cacheRow.Children.Add(_cacheText);

        var clean = Btn("Очистить кэш", "soft", () =>
        {
            var deleted = _kit.ClearCache(0);
            _cacheText.Text = $"Кэш очищен, удалено файлов: {deleted}.";
            RefreshCache();
        });
        cacheRow.Children.Add(clean);
        panel.Children.Add(cacheRow);

        return Card(panel);
    }

    private Control BuildPaths()
    {
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(Text("Где что лежит", Fs + 4, FontWeight.Black, AccentBrush));

        _paths.FontSize = Math.Max(12, Fs - 2);
        _paths.Foreground = TextBrush;
        _paths.TextWrapping = TextWrapping.Wrap;
        _paths.Text = "";
        panel.Children.Add(_paths);
        return Card(panel);
    }

    // ---------------------------------------------------------------- проверки

    private async Task RunChecksAsync()
    {
        if (_busy) return;
        _busy = true;
        _verdict.Text = "Проверяю…";
        _verdict.Foreground = TextBrush;

        try
        {
            var d = await _kit.CheckAsync();

            _checks.Children.Clear();
            _checks.Children.Add(Row(d.PythonRuns, "Python",
                d.PythonRuns
                    ? $"Python {d.PythonVersion} — {d.PythonPath}"
                    : string.IsNullOrWhiteSpace(d.PythonPath)
                        ? "Python не найден на этом компьютере"
                        : $"Python найден, но не запускается: {d.PythonPath}",
                "Скачать Python", !d.PythonRuns, () =>
                {
                    _kit.OpenPythonDownload();
                    return Task.CompletedTask;
                }));

            _checks.Children.Add(Row(d.PackagePresent, "Пакет голоса Silero",
                d.PackagePresent
                    ? "Пакет голоса установлен в этот Python"
                    : d.PythonRuns
                        ? "В этом Python нет пакета silero-tts"
                        : "Сначала нужен Python — без него пакет ставить некуда",
                "Установить голос", !d.PackagePresent && d.PythonRuns, async () => await InstallAsync()));

            _checks.Children.Add(Row(d.EngineAlive, "Движок",
                d.EngineAlive
                    ? $"Движок работает (модель {(string.IsNullOrWhiteSpace(d.EngineModel) ? _kit.Options.Model : d.EngineModel)})"
                    : "Движок не запущен — он поднимается сам при первой озвучке",
                "Запустить движок", !d.EngineAlive, async () => await StartEngineAsync()));

            _checks.Children.Add(Row(d.ModelOnDisk, "Модель голоса",
                d.ModelOnDisk
                    ? $"Модель на диске: {d.ModelSizeMb:0} МБ"
                    : "Модель ещё не скачана (около 150 МБ, скачается при первой озвучке)",
                "Скачать сейчас", !d.ModelOnDisk, async () => await DownloadModelAsync()));

            _verdict.Text = d.Verdict;
            _verdict.Foreground = d.AllReady ? GoodBrush : BadBrush;

            _warnTwoPythons.IsVisible = d.TwoPythons;
            if (d.TwoPythons)
            {
                _warnTwoPythons.Text =
                    $"⚠ На компьютере два Python: выбранный «{d.PythonPath}» и системный «{d.PythonInPath}». " +
                    "Пакет голоса должен стоять в выбранном — иначе движок его не увидит.";
            }

            _installStatus.Text = d.PackagePresent
                ? "Пакет голоса на месте."
                : d.PythonRuns
                    ? "Пакета голоса нет. Кнопка «Установить голос» скачает его один раз (torch около 500 МБ)."
                    : "Сначала установите Python, потом пакет голоса.";

            if (string.IsNullOrWhiteSpace(_pythonBox.Text))
                _pythonBox.Text = d.PythonRuns ? d.PythonPath : "";

            _paths.Text =
                $"Python: {(string.IsNullOrWhiteSpace(d.PythonPath) ? "не найден" : d.PythonPath)}\n" +
                $"Движок: {d.EngineDir}\n" +
                $"Модели: {d.ModelsDir}\n" +
                $"Кэш озвучек: {d.CacheDir}";
        }
        catch (Exception e)
        {
            _verdict.Text = "Проверка не удалась: " + e.Message;
            _verdict.Foreground = BadBrush;
        }
        finally
        {
            _busy = false;
            RefreshCache();
        }
    }

    /// Поле «укажите путь к Python вручную»: работает и когда автопоиск не нашёл,
    /// и когда Python поставили после запуска программы (PATH не обновился).
    private Control BuildPythonPicker()
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Text("Python не нашёлся? Укажите путь вручную", Fs + 2, FontWeight.Black));
        panel.Children.Add(Text(
            "Можно указать папку (например C:\\python314) или сам python.exe. " +
            "Путь сохраняется в config.json программы — перезапускать программу не нужно.", Fs));

        _pythonBox.FontSize = Fs;
        _pythonBox.MinWidth = 520;
        _pythonBox.PlaceholderText = @"C:\python314\python.exe";

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        row.Children.Add(_pythonBox);
        row.Children.Add(Btn("Обзор…", "", () => _ = BrowsePythonAsync()));
        row.Children.Add(Btn("Применить", "primary", () => _ = ApplyPythonAsync()));
        panel.Children.Add(row);

        return Card(panel);
    }

    /// Выбрать python.exe файлом.
    private async Task BrowsePythonAsync()
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Выберите python.exe",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("Python") { Patterns = new[] { "python.exe", "pythonw.exe" } }
                }
            });

            var path = files.FirstOrDefault()?.TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(path))
            {
                _pythonBox.Text = path;
                await ApplyPythonAsync();
            }
        }
        catch (Exception e)
        {
            _installStatus.Text = "Не удалось открыть выбор файла: " + e.Message;
        }
    }

    /// Применить ручной путь: сохранить, проверить, перечитать состояние.
    private async Task ApplyPythonAsync()
    {
        var path = _kit.SetPythonPath(_pythonBox.Text ?? "");
        if (path is null)
        {
            _installStatus.Text = "По этому пути нет python.exe — укажите папку с Python или сам файл.";
            return;
        }

        _pythonBox.Text = path;
        await RunChecksAsync();
    }

    private Control Row(bool ok, string name, string detail, string buttonText, bool showButton, Func<Task>? action)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };

        var mark = Text(ok ? "✅" : "❌", Fs + 4, FontWeight.Black);
        mark.VerticalAlignment = VerticalAlignment.Center;
        mark.Margin = new Thickness(0, 0, 12, 0);

        var texts = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Text(name, Fs, FontWeight.Bold));
        texts.Children.Add(Text(detail, Fs));

        Grid.SetColumn(mark, 0);
        Grid.SetColumn(texts, 1);
        grid.Children.Add(mark);
        grid.Children.Add(texts);

        if (showButton && action is not null)
        {
            Button? button = null;
            button = Btn(buttonText, "primary", async () =>
            {
                if (_busy) return;
                _busy = true;
                if (button is not null) button.IsEnabled = false;
                try { await action(); }
                finally
                {
                    if (button is not null) button.IsEnabled = true;
                    _busy = false;
                }
            });
            button.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(button, 2);
            grid.Children.Add(button);
        }

        return grid;
    }

    private async Task InstallAsync()
    {
        _installStatus.Text = "Установка идёт: скачивается пакет голоса (torch около 500 МБ). Это надолго — не закрывайте окно.";
        _installStatus.Foreground = AccentBrush;
        var ok = await _kit.InstallPackageAsync();
        _installStatus.Text = ok
            ? "Голос установлен — движок перезапущен, можно проверять."
            : "Установка не завершилась. Подробности — в журнале ниже.";
        _installStatus.Foreground = ok ? GoodBrush : BadBrush;
        await RunChecksAsync();
    }

    private async Task StartEngineAsync()
    {
        _installStatus.Text = "Запускаю движок…";
        _installStatus.Foreground = AccentBrush;
        var ok = await _kit.StartAsync();
        _installStatus.Text = ok ? "Движок запущен." : "Движок не поднялся — смотрите журнал ниже.";
        _installStatus.Foreground = ok ? GoodBrush : BadBrush;
        RefreshSpeakers();
        await RunChecksAsync();
    }

    private async Task DownloadModelAsync()
    {
        _testResult.Text = "Скачиваю модель первой фразой — это может занять до минуты.";
        _testResult.Foreground = AccentBrush;
        await _kit.TestAsync();
        _testResult.Text = "Модель должна быть на месте — проверяю.";
        _testResult.Foreground = TextBrush;
        await RunChecksAsync();
    }

    private void RefreshSpeakers()
    {
        try
        {
            var list = _kit.Speakers;
            var selected = _kit.Speaker;
            _speaker.ItemsSource = list;
            foreach (var item in list)
            {
                if (string.Equals(item, selected, StringComparison.OrdinalIgnoreCase))
                {
                    _speaker.SelectedItem = item;
                    break;
                }
            }
        }
        catch { }
    }

    private void RefreshCache()
    {
        try
        {
            _cacheText.Text = $"Кэш озвучек: {_kit.CacheSizeMb():0.0} МБ";
        }
        catch { }
    }

    private void AddLine(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        Dispatcher.UIThread.Post(() =>
        {
            var stamp = DateTime.Now.ToString("HH:mm:ss");
            var text = (_journal.Text ?? "") + $"{stamp} · {message}\n";
            if (text.Length > 40000) text = text[^30000..];
            _journal.Text = text;
            _journal.CaretIndex = text.Length;
        });
    }
}
