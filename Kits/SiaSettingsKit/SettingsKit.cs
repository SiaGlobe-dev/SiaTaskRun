/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;

namespace SiaSettingsKit;

/// Единственная точка входа для программ: загрузить настройки, показать окно, применить к окну.
public static class SettingsKit
{
    private static UiSettings? _current;
    private static string _programDir = "";

    /// Управление изменило настройки (живое применение).
    public static event Action<UiSettings>? Changed;

    public static UiSettings Current
    {
        get
        {
            _current ??= UiSettingsStore.Load(_programDir);
            return _current;
        }
    }

    public static string SettingsPath => UiSettingsStore.PathFor(_programDir);

    /// Значок трея: всегда в папке программы, имя как у файла.
    public static string TrayIconFileName(string programId) => (programId ?? "SiaProgram") + "Tray.ico";

    /// Значок ярлыка — отдельный файл, чтобы ярлык и трей можно было менять независимо.
    public static string LnkIconFileName(string programId) => (programId ?? "SiaProgram") + "_Lnk.ico";

    /// Готовый значок трея из папки программы (или пусто, если его ещё не устанавливали).
    public static string TrayIconPath(string programId)
    {
        var dir = string.IsNullOrWhiteSpace(_programDir) ? AppContext.BaseDirectory : _programDir;
        var path = System.IO.Path.Combine(dir, TrayIconFileName(programId));
        return System.IO.File.Exists(path) ? path : "";
    }

    /// Прочитать ui.json (создаст с настройками по умолчанию, если файла нет).
    public static UiSettings Load(string programDir = "")
    {
        _programDir = programDir ?? "";
        _current = UiSettingsStore.Load(_programDir);
        return _current;
    }

    /// Сохранить текущее состояние на диск (вызывается формой автосохранения).
    public static void Save()
    {
        if (_current is null) return;
        UiSettingsStore.Save(_current, _programDir);
        // Сообщаем всем окнам: настройки изменились — применяем сразу, без перезапуска.
        if (!_raising)
        {
            _raising = true;
            try { RaiseChanged(); } finally { _raising = false; }
        }
    }

    /// Кит — единственный владелец оформления. Панель не меняет значения сама,
    /// а просит кит шагнуть: шрифт и масштаб живут только в настройках.
    public static void StepFontSize(int delta)
    {
        var ui = Current;
        ui.FontSize = Math.Clamp(ui.FontSize + delta, 14, 40);
        Save();
    }

    public static void StepZoom(double delta)
    {
        var ui = Current;
        ui.Zoom = Math.Round(Math.Clamp(ui.Zoom + delta, 0.7, 1.4), 2);
        Save();
    }

    /// Программа может применить изменения, если меняет настройки сама.
    public static void RaiseChangedPublic() => RaiseChanged();

    internal static void RaiseChanged()
    {
        if (_current is null) return;
        Changed?.Invoke(_current);
    }

    /// Сохранение с задержкой: ползунок двигается часто, а файл пишем один раз через 300 мс.
    public static void SaveDebounced()
    {
        _saveTimer?.Stop();
        _saveTimer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer?.Stop();
            Save();
        };
        _saveTimer.Start();
    }

    private static Avalonia.Threading.DispatcherTimer? _saveTimer;
    private static bool _raising;

    /// Показать общее окно настроек: модально и на весь экран.
    private static SettingsWindow? _openSettings;

    /// <summary>
    /// Окно настроек создано. Программа подписывается один раз и навешивает
    /// свой перевод: кит не знает про словари, но и не оставляет окно «забытым».
    /// </summary>
    public static event Action<Window>? WindowOpened;

    public static void ShowSettings(Window owner, SettingsContext context)
    {
        if (_current is null) Load(context.ProgramDir);

        // Держим ссылку на окно: без неё сборщик мусора может закрыть диалог.
        if (_openSettings is { IsVisible: true })
        {
            _openSettings.Activate();
            return;
        }

        _openSettings = new SettingsWindow(context);
        _openSettings.Closed += (_, _) => _openSettings = null;
        WindowOpened?.Invoke(_openSettings);
        _openSettings.ShowDialog(owner);
    }

    /// Применить оформление к окну программы: шрифт, цвета, размеры ползунков.
    /// Программа вызывает один раз при старте и повторно по событию Changed.
    /// Применить оформление к окну программы: шрифт, роли цвета, размеры ползунков.
    /// Программа вызывает один раз при старте и повторно по событию Changed.
    public static void ApplyToWindow(Window window, UiSettings ui)
    {
        EnsureStyles(window);

        // Пресет кита управляет и системными шаблонами Avalonia (Fluent dark/light):
        // без этого тёмная палитра даёт светлые поля ввода, полосы прокрутки и диалоги.
        if (Application.Current is { } application)
        {
            application.RequestedThemeVariant = IsDarkTheme(ui) ? ThemeVariant.Dark : ThemeVariant.Light;
        }

        window.FontSize = ui.FontSize;
        window.Background = Brush(ui.BackgroundColor, "#F2F5FA");
        window.Foreground = Brush(ui.TextColor, "#0F2340");

        // Ползунки: наведение и нажатие двигают цвет к контрасту, а не всегда «темнее».
        window.Resources["ThumbW"] = ui.SliderThumbWidth;
        window.Resources["ThumbH"] = ui.SliderThumbHeight;
        window.Resources["TrackThick"] = ui.SliderTrackThickness;
        var thumbColor = Brush(ui.SliderThumbColor, "#12284A").Color;
        window.Resources["ThumbBrush"] = new SolidColorBrush(thumbColor);
        window.Resources["ThumbBrushHover"] = new SolidColorBrush(Shift(thumbColor, 0.14));
        window.Resources["ThumbBrushPressed"] = new SolidColorBrush(Shift(thumbColor, 0.26));
        window.Resources["TrackBrush"] = Brush(ui.SliderTrackColor, "#DCE7FA");
        window.Resources["ThumbBorderBrush"] = new SolidColorBrush(ContrastFor(thumbColor));

        // Роли текста: основной, заголовки, подписи, акцент.
        window.Resources["TextBrush"] = Brush(ui.TextColor, "#0F2340");
        window.Resources["HeadingBrush"] = Brush(ui.HeadingColor, "#1A56DB");
        window.Resources["AccentBrush"] = Brush(ui.AccentColor, "#1A56DB");
        window.Resources["MutedBrush"] = Brush(ui.MutedTextColor, "#64748B");

        // Роли фона: окно, панель шапки, карточки/поля, рамка блоков.
        window.Resources["BgBrush"] = Brush(ui.BackgroundColor, "#F2F5FA");
        window.Resources["PanelBrush"] = Brush(ui.PanelBackgroundColor, "#3568B0");
        window.Resources["CardBg"] = ui.SolidBackground
            ? Brushes.Transparent
            : Brush(ui.CardBackgroundColor, "#FFFFFF");
        window.Resources["CardBorder"] = ui.SolidBackground
            ? Brushes.Transparent
            : Brush(ui.CardBorderColor, "#D7E2F2");
        // CardLine — прежнее имя той же рамки блоков: его читает окно настроек и программы.
        window.Resources["CardLine"] = window.Resources["CardBorder"];
        // Толщина рамки, скругление и зазоры — тоже токены: окна, которые их читают,
        // сами становятся компактными при «сплошном фоне».
        window.Resources["CardStroke"] = new Thickness(ui.SolidBackground ? 0 : ui.CardBorderThickness);
        window.Resources["CardRadius"] = new CornerRadius(ui.CardRadius);
        window.Resources["CardGap"] = ui.SolidBackground ? 2.0 : 12.0;
        window.Resources["CardMargin"] = new Thickness(ui.SolidBackground ? 0 : 14);

        // Роли кнопок: фон, текст, наведение и нажатие.
        var buttonColor = Brush(ui.ButtonColor, "#1A56DB").Color;
        window.Resources["ButtonBrush"] = new SolidColorBrush(buttonColor);
        window.Resources["ButtonBrushHover"] = new SolidColorBrush(Shift(buttonColor, 0.12));
        window.Resources["ButtonBrushPressed"] = new SolidColorBrush(Shift(buttonColor, 0.22));
        window.Resources["ButtonTextBrush"] = Brush(ui.ButtonTextColor, "#FFFFFF");
        window.Resources["ButtonSoft"] = new SolidColorBrush(WithAlpha(buttonColor, 26));
        window.Resources["ButtonSoftHover"] = new SolidColorBrush(WithAlpha(buttonColor, 48));
        window.Resources["ButtonSoftPressed"] = new SolidColorBrush(WithAlpha(buttonColor, 74));
    }

    /// <summary>Тёмная ли тема: по имени пресета, а для «своей» — по яркости фона окна.</summary>
    public static bool IsDarkTheme(UiSettings ui)
    {
        if (string.Equals(ui.ThemeName, UiThemes.Dark, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(ui.ThemeName, UiThemes.Light, StringComparison.OrdinalIgnoreCase)
            || string.Equals(ui.ThemeName, UiThemes.Blue, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var background = Brush(ui.BackgroundColor, "#F2F5FA").Color;
        return RelativeLuminance(background) < 0.3;
    }

    /// Сдвиг цвета к контрасту: тёмный светлеет, светлый темнеет.
    public static Color Shift(Color color, double amount)
    {
        var factor = Math.Clamp(amount, 0, 1);
        var toWhite = RelativeLuminance(color) < 0.5;
        byte Mix(byte channel) => (byte)Math.Round(toWhite
            ? channel + (255 - channel) * factor
            : channel * (1 - factor));
        return Color.FromArgb(color.A, Mix(color.R), Mix(color.G), Mix(color.B));
    }

    /// Контрастный цвет поверх указанного: белый на тёмном, тёмный на светлом.
    public static Color ContrastFor(Color color) =>
        RelativeLuminance(color) < 0.55 ? Color.Parse("#FFFFFF") : Color.Parse("#1F2430");

    /// Относительная яркость по WCAG.
    public static double RelativeLuminance(Color color)
    {
        static double Channel(byte value)
        {
            var v = value / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }

    /// Коэффициент контраста по WCAG (1 — не видно, 21 — максимум).
    public static double ContrastRatio(Color first, Color second)
    {
        var a = RelativeLuminance(first);
        var b = RelativeLuminance(second);
        var high = Math.Max(a, b);
        var low = Math.Min(a, b);
        return (high + 0.05) / (low + 0.05);
    }
    /// Затемняем цвет кнопки для наведения и нажатия — работает для любого выбранного цвета.
    public static Color Darken(Color color, double factor)
    {
        var f = Math.Clamp(factor, 0, 1);
        return Color.FromArgb(color.A,
            (byte)Math.Round(color.R * f),
            (byte)Math.Round(color.G * f),
            (byte)Math.Round(color.B * f));
    }

    /// Тот же цвет кнопки, но полупрозрачный — для «мягких» кнопок и рамок.
    public static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    public static SolidColorBrush Brush(string value, string fallback)
    {
        var color = Color.TryParse(value ?? "", out var c) ? c : Color.Parse(fallback);
        return new SolidColorBrush(color);
    }

    /// Подключает к окну стили кита и тему выбора цвета (программе об этом думать не нужно).
    internal static void EnsureStyles(Window window)
    {
        var uri = new Uri("avares://SiaSettingsKit/Styles/SettingsTheme.axaml");
        var source = new Uri("avares://SiaSettingsKit/Styles/SettingsTheme.axaml");
        bool has = false;
        foreach (var st in window.Styles)
        {
            if (st is StyleInclude inc && inc.Source == source) { has = true; break; }
        }
        if (!has)
        {
            var include = new StyleInclude(new Uri("avares://SiaSettingsKit/")) { Source = source };
            window.Styles.Add(include);
        }

        var cpUri = new Uri("avares://Avalonia.Controls.ColorPicker/Themes/Fluent/Fluent.xaml");
        bool hasColorPicker = false;
        if (Application.Current is { } app)
        {
            foreach (var st in app.Styles)
            {
                if (st is StyleInclude inc && inc.Source == cpUri) { hasColorPicker = true; break; }
            }
            if (!hasColorPicker)
            {
                app.Styles.Add(new StyleInclude(new Uri("avares://Avalonia.Controls.ColorPicker/")) { Source = cpUri });
            }
        }
    }
}
