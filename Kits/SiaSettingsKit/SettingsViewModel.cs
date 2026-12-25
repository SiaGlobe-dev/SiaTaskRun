/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia.Media;

namespace SiaSettingsKit;

/// Строка «подпись — значение» для вкладок «Общее» и «О программе».
public sealed class InfoRow
{
    public string Label { get; init; } = "";
    public string Value { get; init; } = "";
}

public sealed class RelayCommand : ICommand
{
    private readonly Action _action;
    public RelayCommand(Action action) => _action = action;
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => _action();
}

/// Модель представления окна настроек: экран привязан к её свойствам, сохранение — здесь же.
public sealed class SettingsViewModel : INotifyPropertyChanged
{
    private readonly UiSettings _ui;
    private readonly UiSettings _snapshot;

    public SettingsViewModel(SettingsContext context)
    {
        Context = context;
        SettingsKit.Load(context.ProgramDir);
        _ui = SettingsKit.Current;
        _snapshot = _ui.Clone();

        GeneralRows = new ObservableCollection<InfoRow>();
        foreach (var (label, value) in context.GeneralRows)
        {
            GeneralRows.Add(new InfoRow { Label = label, Value = value });
        }

        AboutRows = new ObservableCollection<InfoRow>
        {
            new() { Label = "Программа", Value = context.ProgramName },
            new() { Label = "Версия", Value = context.Version },
            new() { Label = "Разработчик", Value = "Elena Me, SiaGlobe" },
            new() { Label = "Лицензия", Value = "MIT" },
            new() { Label = "Сайт", Value = "https://siaplc.ru" },
            new() { Label = "Настройки интерфейса", Value = SettingsKit.SettingsPath }
        };

        CheckUpdatesCommand = new RelayCommand(CheckUpdates);
        RunUpdaterCommand = new RelayCommand(RunUpdaterApp);
        MakeShortcutCommand = new RelayCommand(MakeShortcut);
        ResetAppearanceCommand = new RelayCommand(ResetAppearance);
        ApplyLightThemeCommand = new RelayCommand(() => ApplyTheme(UiThemes.Light));
        ApplyDarkThemeCommand = new RelayCommand(() => ApplyTheme(UiThemes.Dark));
        ApplyBlueThemeCommand = new RelayCommand(() => ApplyTheme(UiThemes.Blue));
        ResetSlidersCommand = new RelayCommand(ResetSliders);
        AddCircleCommand = new RelayCommand(AddCircle);
        RemoveCircleCommand = new RelayCommand(RemoveCircle);
        InstallTrayIconCommand = new RelayCommand(InstallTrayIcon);
        SaveIconCommand = new RelayCommand(SaveIcon);
        PasteSampleSvgCommand = new RelayCommand(PasteSampleSvg);
        FontMinusCommand = new RelayCommand(() => FontSize -= 1);
        FontPlusCommand = new RelayCommand(() => FontSize += 1);
        ZoomMinusCommand = new RelayCommand(() => Zoom = Math.Round(Zoom - 0.05, 2));
        ZoomPlusCommand = new RelayCommand(() => Zoom = Math.Round(Zoom + 0.05, 2));

        _selectedVariant = string.IsNullOrWhiteSpace(_ui.IconVariant) ? "default" : _ui.IconVariant;
        RebuildCircleRows();
        ReloadGallery();
        UpdateContrast();
    }

    public SettingsContext Context { get; }

    /// Размеры шрифта для привязок во вкладках.
    public double UiFontSize => _ui.FontSize;
    public double TitleFontSize => _ui.FontSize + 4;

    public string ProgramName => Context.ProgramName;
    public string Version => Context.Version;
    public string SettingsPath => SettingsKit.SettingsPath;

    /// Подвал окна настроек: служебная метка MANIFEST-FOOTER-FREE живёт ТОЛЬКО этим комментарием
    /// и в интерфейс не выводится. Виден человеку только текст футера — по стандарту экосистемы.
    // MANIFEST-FOOTER-FREE
    public string FooterText => "SiaGlobe © 2026 · Сайт: https://siaplc.ru · Разработчик: Elena Me · https://vk.ru/siaplc · Лицензия: MIT";
    public ObservableCollection<InfoRow> GeneralRows { get; }
    public ObservableCollection<InfoRow> AboutRows { get; }

    public ICommand CheckUpdatesCommand { get; }
    public ICommand RunUpdaterCommand { get; }
    public ICommand MakeShortcutCommand { get; }
    public ICommand ResetAppearanceCommand { get; }
    public ICommand ApplyLightThemeCommand { get; }
    public ICommand ApplyDarkThemeCommand { get; }
    public ICommand ApplyBlueThemeCommand { get; }
    public ICommand ResetSlidersCommand { get; }
    public ICommand FontMinusCommand { get; }
    public ICommand FontPlusCommand { get; }
    public ICommand ZoomMinusCommand { get; }
    public ICommand ZoomPlusCommand { get; }

    private string _note = "";
    private string _contrastWarning = "";
    private bool _hasContrastWarning;
    public string Note { get => _note; set { _note = value; OnPropertyChanged(); } }

    // ------------------------------ Оформление ------------------------------

    public double FontSize
    {
        get => _ui.FontSize;
        set
        {
            _ui.FontSize = Math.Clamp(value, 14, 40);
            OnPropertyChanged();
            OnPropertyChanged(nameof(FontSizeText));
            OnPropertyChanged(nameof(UiFontSize));
            Touch();
        }
    }

    public string FontSizeText => $"Размер шрифта: {_ui.FontSize:0}";

    public double Zoom
    {
        get => _ui.Zoom;
        set
        {
            _ui.Zoom = Math.Round(Math.Clamp(value, 0.7, 1.4), 2);
            OnPropertyChanged();
            OnPropertyChanged(nameof(ZoomText));
            OnPropertyChanged(nameof(ZoomTransform));
            OnPropertyChanged(nameof(UiFontSize));
            Touch();
        }
    }

    public string ZoomText => $"Масштаб: {_ui.Zoom * 100:0}%";

    /// Масштаб окна настроек.
    public Avalonia.Media.ScaleTransform ZoomTransform => new(_ui.Zoom, _ui.Zoom);

    public Color TextColor
    {
        get => Parse(_ui.TextColor, "#0F2340");
        set { _ui.TextColor = value.ToString(); OnPropertyChanged(); AppearanceEdited(); }
    }

    public Color HeadingColor
    {
        get => Parse(_ui.HeadingColor, "#1A56DB");
        set { _ui.HeadingColor = value.ToString(); OnPropertyChanged(); AppearanceEdited(); }
    }

    public Color BackgroundColor
    {
        get => Parse(_ui.BackgroundColor, "#F2F5FA");
        set { _ui.BackgroundColor = value.ToString(); OnPropertyChanged(); AppearanceEdited(); }
    }

    /// Фон кастомной панели окна (шапки программы).
    public Color PanelBackgroundColor
    {
        get => Parse(_ui.PanelBackgroundColor, "#3568B0");
        set { _ui.PanelBackgroundColor = value.ToString(); OnPropertyChanged(); AppearanceEdited(); }
    }

    /// Фон карточек и полей ввода.
    public Color CardBackgroundColor
    {
        get => Parse(_ui.CardBackgroundColor, "#FFFFFF");
        set { _ui.CardBackgroundColor = value.ToString(); OnPropertyChanged(); AppearanceEdited(); }
    }

    /// Второстепенный текст: подписи, подсказки, служебные строки.
    public Color MutedTextColor
    {
        get => Parse(_ui.MutedTextColor, "#64748B");
        set { _ui.MutedTextColor = value.ToString(); OnPropertyChanged(); AppearanceEdited(); }
    }

    /// Акцент: активные вкладки, ссылки, выделенные значения.
    public Color AccentColor
    {
        get => Parse(_ui.AccentColor, "#1A56DB");
        set { _ui.AccentColor = value.ToString(); OnPropertyChanged(); AppearanceEdited(); }
    }

    public Color ButtonColor
    {
        get => Parse(_ui.ButtonColor, "#1A56DB");
        set { _ui.ButtonColor = value.ToString(); OnPropertyChanged(); AppearanceEdited(); }
    }

    /// Цвет надписи на основной кнопке.
    public Color ButtonTextColor
    {
        get => Parse(_ui.ButtonTextColor, "#FFFFFF");
        set { _ui.ButtonTextColor = value.ToString(); OnPropertyChanged(); AppearanceEdited(); }
    }

    // ------------------------------ Темы ------------------------------

    public bool IsLightPreset => _ui.ThemeName == UiThemes.Light;

    public bool IsDarkPreset => _ui.ThemeName == UiThemes.Dark;

    public bool IsBluePreset => _ui.ThemeName == UiThemes.Blue;

    public string ThemeLabel
    {
        get
        {
            var palette = UiThemes.Find(_ui.ThemeName);
            return palette is null ? "Своя палитра" : "Пресет: " + palette.Title;
        }
    }

    /// Предупреждение о нечитаемых парах «фон + текст» (по WCAG).
    public string ContrastWarning
    {
        get => _contrastWarning;
        private set { _contrastWarning = value; OnPropertyChanged(); }
    }

    public bool HasContrastWarning
    {
        get => _hasContrastWarning;
        private set { _hasContrastWarning = value; OnPropertyChanged(); }
    }
    // ------------------------------ Ползунки ------------------------------

    public double SliderTrackThickness
    {
        get => _ui.SliderTrackThickness;
        set
        {
            _ui.SliderTrackThickness = Math.Clamp(value, 4, 20);
            OnPropertyChanged();
            OnPropertyChanged(nameof(TrackThicknessText));
            Touch();
        }
    }

    public string TrackThicknessText => $"Толщина шкалы: {_ui.SliderTrackThickness:0}  (4–20)";

    public double SliderThumbWidth
    {
        get => _ui.SliderThumbWidth;
        set
        {
            _ui.SliderThumbWidth = Math.Clamp(value, 6, 40);
            OnPropertyChanged();
            OnPropertyChanged(nameof(ThumbWidthText));
            Touch();
        }
    }

    public string ThumbWidthText => $"Ширина бегунка: {_ui.SliderThumbWidth:0}  (6–40)";

    public double SliderThumbHeight
    {
        get => _ui.SliderThumbHeight;
        set
        {
            _ui.SliderThumbHeight = Math.Clamp(value, 12, 40);
            OnPropertyChanged();
            OnPropertyChanged(nameof(ThumbHeightText));
            Touch();
        }
    }

    public string ThumbHeightText => $"Высота бегунка: {_ui.SliderThumbHeight:0}  (12–40)";

    public Color SliderThumbColor
    {
        get => Parse(_ui.SliderThumbColor, "#12284A");
        set { _ui.SliderThumbColor = value.ToString(); OnPropertyChanged(); Touch(); }
    }

    public Color SliderTrackColor
    {
        get => Parse(_ui.SliderTrackColor, "#DCE7FA");
        set { _ui.SliderTrackColor = value.ToString(); OnPropertyChanged(); Touch(); }
    }

    // ------------------------------ Поведение ------------------------------

    public bool StartInTray
    {
        get => _ui.StartInTray;
        set { _ui.StartInTray = value; OnPropertyChanged(); Touch(); }
    }

    public bool OpenMaximized
    {
        get => _ui.OpenMaximized;
        set { _ui.OpenMaximized = value; OnPropertyChanged(); Touch(); }
    }

    public bool ShowTrayTooltip
    {
        get => _ui.ShowTrayTooltip;
        set { _ui.ShowTrayTooltip = value; OnPropertyChanged(); Touch(); }
    }

    // ------------------------------ Блоки (карточки) ------------------------------

    /// Сплошной фон: блоки растворяются в фоне программы и прижимаются друг к другу.
    public bool SolidBackground
    {
        get => _ui.SolidBackground;
        set { _ui.SolidBackground = value; OnPropertyChanged(); Touch(); }
    }

    public double CardBorderThickness
    {
        get => _ui.CardBorderThickness;
        set
        {
            _ui.CardBorderThickness = Math.Round(Math.Clamp(value, 0, 8));
            OnPropertyChanged();
            OnPropertyChanged(nameof(CardBorderText));
            Touch();
        }
    }

    public string CardBorderText => $"Толщина рамки блоков: {_ui.CardBorderThickness:0}  (0–8)";

    public double CardRadius
    {
        get => _ui.CardRadius;
        set
        {
            _ui.CardRadius = Math.Round(Math.Clamp(value, 0, 32));
            OnPropertyChanged();
            OnPropertyChanged(nameof(CardRadiusText));
            Touch();
        }
    }

    public string CardRadiusText => $"Скругление блоков: {_ui.CardRadius:0}  (0–32)";

    /// Цвет рамки блоков (карточек) — рядом с толщиной, чтобы настраивать в одном месте.
    public Color CardBorderColor
    {
        get => Parse(_ui.CardBorderColor, "#D7E2F2");
        set { _ui.CardBorderColor = value.ToString(); OnPropertyChanged(); Touch(); }
    }

    // ------------------------------ Значок (ярлык и трей) ------------------------------

    private readonly List<IconCircleRow> _circleRows = new();

    /// Круги значка (1–3). Редактируются плитками, как в эталоне web-кита.
    public ObservableCollection<IconCircleRow> CircleRows { get; } = new();

    /// Превью собирается заново при каждом изменении — так картинка обновляется сразу.
    public IconSpec IconPreviewSpec => _ui.Icon.Clone();

    public Color IconBg
    {
        get => Parse(_ui.Icon.Bg, "#17A38F");
        set { _ui.Icon.Bg = value.ToString(); IconTouched(); }
    }

    public double IconRadius
    {
        get => _ui.Icon.Radius;
        set
        {
            _ui.Icon.Radius = Math.Round(Math.Clamp(value, 0, 32));
            OnPropertyChanged();
            OnPropertyChanged(nameof(IconRadiusText));
            IconTouched();
        }
    }

    public string IconRadiusText => $"Скругление: {_ui.Icon.Radius:0}   (0 — квадрат, 32 — круг)";

    public string LetterText
    {
        get => _ui.Icon.Letter.Text;
        set
        {
            // Для ярлыка достаточно трёх знаков — больше в значке не прочитать.
            var text = (value ?? "").Trim();
            if (text.Length > 3) text = text.Substring(0, 3);
            _ui.Icon.Letter.Text = text;
            OnPropertyChanged();
            IconTouched();
        }
    }

    public double LetterSize
    {
        get => _ui.Icon.Letter.Size;
        set
        {
            // Диапазон у ползунка общий (8–90), а допустимые значения зависят от режима.
            var min = IsSvgMode ? 20 : 8;
            var max = IsSvgMode ? 90 : 48;
            _ui.Icon.Letter.Size = Math.Round(Math.Clamp(value, min, max));
            OnPropertyChanged();
            OnPropertyChanged(nameof(LetterSizeText));
            IconTouched();
        }
    }

    public string LetterSizeText => IsSvgMode
        ? $"Масштаб иконки: {_ui.Icon.Letter.Size:0}%  (20–90)"
        : $"Размер: {_ui.Icon.Letter.Size:0}   (8–48)";

    public double LetterDy
    {
        get => _ui.Icon.Letter.Dy;
        set
        {
            _ui.Icon.Letter.Dy = Math.Round(Math.Clamp(value, -16, 16));
            OnPropertyChanged();
            OnPropertyChanged(nameof(LetterDyText));
            IconTouched();
        }
    }

    public string LetterDyText => $"Сдвиг: {_ui.Icon.Letter.Dy:0}   (−16…16)";

    public Color LetterColor
    {
        get => Parse(_ui.Icon.Letter.Color, "#FFFFFF");
        set { _ui.Icon.Letter.Color = value.ToString(); IconTouched(); }
    }

    /// Режим глифа: буква или SVG-иконка.
    public bool IsSvgMode
    {
        get => _ui.Icon.Letter.IsSvg;
        set
        {
            if (value == _ui.Icon.Letter.IsSvg) return;
            _ui.Icon.Letter.Mode = value ? "svg" : "text";

            // Сначала объявляем новый диапазон ползунка, потом ставим значение —
            // иначе слайдер обрежет его старым максимумом.
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsTextMode));
            OnPropertyChanged(nameof(LetterSizeMin));
            OnPropertyChanged(nameof(LetterSizeMax));
            OnPropertyChanged(nameof(LetterStep));

            _ui.Icon.Letter.Size = value ? 60 : 34;
            OnPropertyChanged(nameof(LetterSize));
            OnPropertyChanged(nameof(LetterSizeText));
            OnPropertyChanged(nameof(SvgHint));
            IconTouched();
        }
    }

    public bool IsTextMode => !_ui.Icon.Letter.IsSvg;

    public string SvgCode
    {
        get => _ui.Icon.Letter.Svg;
        set
        {
            _ui.Icon.Letter.Svg = value ?? "";
            OnPropertyChanged();
            OnPropertyChanged(nameof(SvgHint));
            IconTouched();
        }
    }

    /// Подсказка под полем: распознан контур или нет.
    public string SvgHint
    {
        get
        {
            if (!IsSvgMode) return "";
            var code = (_ui.Icon.Letter.Svg ?? "").Trim();
            if (code.Length == 0) return "Вставь SVG-код: весь тег <svg>…</svg> или Path Data.";
            return SvgGlyph.IsValid(code) ? "SVG распознан — иконка уже в значке." : "SVG не распознан: проверь код.";
        }
    }

    public double LetterSizeMin => 8;
    public double LetterSizeMax => 90;

    /// Шаг ползунка размера: у буквы — пункты, у SVG — проценты.
    public double LetterStep => 1;

    public ICommand PasteSampleSvgCommand { get; }

    /// Пример: контур монитора, как в наборах SiaIcons.
    private const string SampleSvg =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 64 64\">" +
        "<rect x=\"6\" y=\"10\" width=\"52\" height=\"34\" rx=\"4\" fill=\"#FFFFFF\" stroke=\"#0F2340\" stroke-width=\"3\"/>" +
        "<rect x=\"11\" y=\"15\" width=\"42\" height=\"24\" rx=\"2\" fill=\"#7EC8F2\"/>" +
        "<rect x=\"28\" y=\"44\" width=\"8\" height=\"6\" fill=\"#FFFFFF\"/>" +
        "<rect x=\"19\" y=\"50\" width=\"26\" height=\"5\" rx=\"2\" fill=\"#FFFFFF\"/>" +
        "</svg>";

    private void PasteSampleSvg()
    {
        IsSvgMode = true;
        SvgCode = SampleSvg;
        Note = "Пример SVG вставлен — посмотри превью значка.";
    }

    /// Плитки галереи: «Стандарт» и значки из загруженных наборов.
    public ObservableCollection<GalleryTile> Gallery { get; } = new();

    private string _selectedVariant = "default";
    public string SelectedVariant
    {
        get => _selectedVariant;
        set
        {
            _selectedVariant = string.IsNullOrWhiteSpace(value) ? "default" : value;
            _ui.IconVariant = _selectedVariant;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedVariantText));
            foreach (var tile in Gallery) tile.IsSelected = tile.Id == _selectedVariant;
            Touch();
        }
    }

    public string SelectedVariantText
    {
        get
        {
            var tile = Gallery.FirstOrDefault(t => t.Id == _selectedVariant);
            return "Выбран: " + (tile?.Label ?? "Стандарт");
        }
    }

    public ICommand AddCircleCommand { get; }
    public ICommand RemoveCircleCommand { get; }
    public ICommand InstallTrayIconCommand { get; }
    public ICommand SaveIconCommand { get; }

    private void IconTouched()
    {
        OnPropertyChanged(nameof(IconPreviewSpec));
        Touch();
        RefreshDefaultTile();
    }

    /// Собрать галерею заново: «Стандарт» рисуем сами, наборы берём из папки icons.
    public void ReloadGallery()
    {
        Gallery.Clear();

        Gallery.Add(new GalleryTile
        {
            Id = "default",
            Label = "Стандарт",
            Bitmap = BitmapFromSpec(_ui.Icon, 96),
            IsSelected = _selectedVariant == "default"
        });

        foreach (var v in IconSet.Load(Context.ProgramDir))
        {
            Gallery.Add(new GalleryTile
            {
                Id = v.Id,
                Label = v.Label,
                Bitmap = BitmapFromFile(v.PngPath),
                IcoPath = v.IcoPath,
                IsSelected = _selectedVariant == v.Id
            });
        }

        if (!Gallery.Any(t => t.Id == _selectedVariant)) _selectedVariant = "default";
        OnPropertyChanged(nameof(SelectedVariant));
        OnPropertyChanged(nameof(SelectedVariantText));
    }

    private void RefreshDefaultTile()
    {
        var tile = Gallery.FirstOrDefault(t => t.Id == "default");
        if (tile is null) return;
        tile.Bitmap = BitmapFromSpec(_ui.Icon, 96);
    }

    private static Avalonia.Media.Imaging.Bitmap? BitmapFromSpec(IconSpec spec, int size)
    {
        try
        {
            using var ms = new System.IO.MemoryStream(IconRenderer.RenderPng(spec, size));
            return new Avalonia.Media.Imaging.Bitmap(ms);
        }
        catch { return null; }
    }

    private static Avalonia.Media.Imaging.Bitmap? BitmapFromFile(string path)
    {
        try
        {
            return string.IsNullOrWhiteSpace(path) || !System.IO.File.Exists(path)
                ? null
                : new Avalonia.Media.Imaging.Bitmap(path);
        }
        catch { return null; }
    }

    /// Записать значок в файл программы. Возвращает путь или пустую строку.
    private string WriteIcon(string fileName)
    {
        var tile = Gallery.FirstOrDefault(t => t.Id == _selectedVariant);
        var dir = string.IsNullOrWhiteSpace(Context.ProgramDir) ? AppContext.BaseDirectory : Context.ProgramDir;
        var target = System.IO.Path.Combine(dir, fileName);
        try
        {
            if (tile is not null && tile.Id != "default" && !string.IsNullOrWhiteSpace(tile.IcoPath))
            {
                IconRenderer.CopyIcoFile(tile.IcoPath, target);
            }
            else
            {
                IconRenderer.WriteIco(_ui.Icon, target);
            }
            return target;
        }
        catch (Exception e)
        {
            Note = "Не удалось записать значок: " + e.Message;
            return "";
        }
    }

    /// Кнопка «Установить значок трея»: пишем файл и просим программу применить его.
    private void InstallTrayIcon()
    {
        var path = WriteIcon(SettingsKit.TrayIconFileName(Context.ProgramId));
        if (path.Length == 0) return;
        SettingsKit.RaiseChangedPublic();
        // .ico уже на диске — обновляем кэш значков Проводника одним вызовом в самом конце.
        ShellRefresh.Icons();
        Note = "Значок трея установлен: " + System.IO.Path.GetFileName(path);
    }

    /// Кнопка «Сохранить значок в папку программы»: оба файла сразу.
    private void SaveIcon()
    {
        var tray = WriteIcon(SettingsKit.TrayIconFileName(Context.ProgramId));
        var lnk = WriteIcon(SettingsKit.LnkIconFileName(Context.ProgramId));
        if (tray.Length == 0 || lnk.Length == 0) return;
        ShellRefresh.Icons();
        Note = "Значки сохранены в папку программы: " +
               System.IO.Path.GetFileName(lnk) + ", " + System.IO.Path.GetFileName(tray);
    }

    private void AddCircle()
    {
        if (_ui.Icon.Circles.Count >= 3) return;
        _ui.Icon.Circles.Add(new IconCircle
        {
            Bg = "#FFFFFF",
            Frame = "#003BB8",
            W = 3,
            R = _ui.Icon.Circles.Count == 0 ? 20 : 10
        });
        RebuildCircleRows();
        IconTouched();
    }

    private void RemoveCircle()
    {
        if (_ui.Icon.Circles.Count == 0) return;
        _ui.Icon.Circles.RemoveAt(_ui.Icon.Circles.Count - 1);
        RebuildCircleRows();
        IconTouched();
    }

    private void RebuildCircleRows()
    {
        foreach (var row in _circleRows) row.Detach();
        _circleRows.Clear();
        CircleRows.Clear();

        for (var i = 0; i < _ui.Icon.Circles.Count; i++)
        {
            var circle = _ui.Icon.Circles[i];
            var row = new IconCircleRow(i + 1, circle, IconTouched);
            _circleRows.Add(row);
            CircleRows.Add(row);
        }

        OnPropertyChanged(nameof(CanRemoveCircle));
    }

    public bool CanRemoveCircle => _ui.Icon.Circles.Count > 0;

    // ------------------------------ действия ------------------------------

    /// Применить к окнам и сохранить (с задержкой, чтобы не писать файл на каждый пиксель).
    private void Touch()
    {
        SettingsKit.SaveDebounced();
        SettingsKit.RaiseChanged();
    }

    public void Commit() => SettingsKit.Save();

    public void Rollback()
    {
        _ui.CopyFrom(_snapshot);
        SettingsKit.Save();
        SettingsKit.RaiseChanged();
        Refresh();
    }

    private void Refresh()
    {
        OnPropertyChanged(nameof(FontSize));
        OnPropertyChanged(nameof(FontSizeText));
        OnPropertyChanged(nameof(Zoom));
        OnPropertyChanged(nameof(ZoomText));
        OnPropertyChanged(nameof(TextColor));
        OnPropertyChanged(nameof(HeadingColor));
        OnPropertyChanged(nameof(BackgroundColor));
        OnPropertyChanged(nameof(PanelBackgroundColor));
        OnPropertyChanged(nameof(ButtonColor));
        OnPropertyChanged(nameof(SliderTrackThickness));
        OnPropertyChanged(nameof(TrackThicknessText));
        OnPropertyChanged(nameof(SliderThumbWidth));
        OnPropertyChanged(nameof(ThumbWidthText));
        OnPropertyChanged(nameof(SliderThumbHeight));
        OnPropertyChanged(nameof(ThumbHeightText));
        OnPropertyChanged(nameof(SliderThumbColor));
        OnPropertyChanged(nameof(SliderTrackColor));
        OnPropertyChanged(nameof(StartInTray));
        OnPropertyChanged(nameof(OpenMaximized));
        OnPropertyChanged(nameof(ShowTrayTooltip));
        OnPropertyChanged(nameof(SolidBackground));
        OnPropertyChanged(nameof(CardBorderThickness));
        OnPropertyChanged(nameof(CardBorderText));
        OnPropertyChanged(nameof(CardRadius));
        OnPropertyChanged(nameof(CardRadiusText));
        OnPropertyChanged(nameof(CardBorderColor));
        OnPropertyChanged(nameof(CardBackgroundColor));
        OnPropertyChanged(nameof(MutedTextColor));
        OnPropertyChanged(nameof(AccentColor));
        OnPropertyChanged(nameof(ButtonTextColor));
        OnPropertyChanged(nameof(IsLightPreset));
        OnPropertyChanged(nameof(IsDarkPreset));
        OnPropertyChanged(nameof(IsBluePreset));
        OnPropertyChanged(nameof(ThemeLabel));
        UpdateContrast();
        OnPropertyChanged(nameof(IconBg));
        OnPropertyChanged(nameof(IconRadius));
        OnPropertyChanged(nameof(IconRadiusText));
        OnPropertyChanged(nameof(IconPreviewSpec));
        OnPropertyChanged(nameof(LetterText));
        OnPropertyChanged(nameof(LetterSize));
        OnPropertyChanged(nameof(LetterSizeText));
        OnPropertyChanged(nameof(LetterSizeMin));
        OnPropertyChanged(nameof(LetterSizeMax));
        OnPropertyChanged(nameof(LetterDy));
        OnPropertyChanged(nameof(LetterDyText));
        OnPropertyChanged(nameof(LetterColor));
        OnPropertyChanged(nameof(IsSvgMode));
        OnPropertyChanged(nameof(IsTextMode));
        OnPropertyChanged(nameof(SvgCode));
        OnPropertyChanged(nameof(SvgHint));
    }

    private void ResetAppearance()
    {
        var d = UiSettings.Defaults();
        UiThemes.Apply(_ui, UiThemes.Blue);
        _ui.FontSize = d.FontSize;
        _ui.Zoom = d.Zoom;
        _ui.SolidBackground = d.SolidBackground;
        _ui.CardBorderThickness = d.CardBorderThickness;
        _ui.CardRadius = d.CardRadius;
        Touch();
        Refresh();
        Note = "Оформление вернули к стандартному (тема «Синяя»).";
    }

    private void ResetSliders()
    {
        var d = UiSettings.Defaults();
        _ui.SliderTrackThickness = d.SliderTrackThickness;
        _ui.SliderThumbWidth = d.SliderThumbWidth;
        _ui.SliderThumbHeight = d.SliderThumbHeight;
        _ui.SliderTrackColor = d.SliderTrackColor;
        _ui.SliderThumbColor = d.SliderThumbColor;
        Touch();
        Refresh();
        Note = "Ползунки вернули как было.";
    }

    /// Пресет задаёт всю палитру разом — пары «фон + текст» не разъезжаются.
    private void ApplyTheme(string name)
    {
        if (!UiThemes.Apply(_ui, name))
        {
            return;
        }

        Touch();
        Refresh();
        var title = UiThemes.Find(name)?.Title ?? name;
        Note = "Тема «" + title + "» применена ко всей палитре.";
    }

    /// Ручная правка цвета делает тему своей: пресет больше не подсвечивается.
    private void AppearanceEdited()
    {
        _ui.ThemeName = UiThemes.Custom;
        OnPropertyChanged(nameof(IsLightPreset));
        OnPropertyChanged(nameof(IsDarkPreset));
        OnPropertyChanged(nameof(IsBluePreset));
        OnPropertyChanged(nameof(ThemeLabel));
        Touch();
        UpdateContrast();
    }

    /// Читаемость: текст на карточке, на фоне окна, подписи и текст кнопки.
    private void UpdateContrast()
    {
        var text = Parse(_ui.TextColor, "#0F2340");
        var card = Parse(_ui.CardBackgroundColor, "#FFFFFF");
        var window = Parse(_ui.BackgroundColor, "#F2F5FA");
        var muted = Parse(_ui.MutedTextColor, "#64748B");
        var button = Parse(_ui.ButtonColor, "#1A56DB");
        var buttonText = Parse(_ui.ButtonTextColor, "#FFFFFF");

        var problems = new List<string>();
        void Check(string title, Color background, Color foreground, double minimum)
        {
            var ratio = SettingsKit.ContrastRatio(foreground, background);
            if (ratio < minimum)
            {
                problems.Add(title + " — " + ratio.ToString("0.0"));
            }
        }

        Check("текст на карточке", card, text, 4.5);
        Check("текст на фоне окна", window, text, 4.5);
        Check("подписи", card, muted, 3.0);
        Check("текст на кнопке", button, buttonText, 3.0);

        if (problems.Count == 0)
        {
            ContrastWarning = "Читаемость в норме.";
            HasContrastWarning = false;
            return;
        }

        ContrastWarning = "Мало контраста: " + string.Join("; ", problems)
            + ". Возьмите пресет или поправьте цвета.";
        HasContrastWarning = true;
    }

    // ------------------------------ Обновление ------------------------------

    public bool AutoUpdate
    {
        get => _ui.AutoUpdate;
        set { _ui.AutoUpdate = value; OnPropertyChanged(); Touch(); }
    }

    /// Кнопка «Проверить обновление» — запускает SiaUpdater.exe --check (он сам проверит, скачает и установит).
    private void CheckUpdates() => RunUpdater(check: true);

    /// Кнопка «Запустить SiaUpdater» — просто открывает SiaUpdater рядом с программой.
    private void RunUpdaterApp() => RunUpdater(check: false);

    private void RunUpdater(bool check)
    {
        try
        {
            var dir = System.AppContext.BaseDirectory.TrimEnd(System.IO.Path.DirectorySeparatorChar);
            var updater = System.IO.Path.Combine(dir, "SiaUpdater.exe");
            if (!System.IO.File.Exists(updater))
            {
                Note = "Рядом с программой нет SiaUpdater.exe — обновление недоступно.";
                return;
            }

            var exe = Environment.ProcessPath ?? (Context.ProgramId + ".exe");
            var exeName = System.IO.Path.GetFileName(exe);

            var args = check
                ? $"--check --id {Context.ProgramId} --dir \"{dir}\" --exe \"{exeName}\" --pid {Environment.ProcessId} " +
                  $"--version {Context.Version} --mode {Context.Mode} --name \"{Context.ProgramName}\" " +
                  $"--kill \"{exeName}\" --log --show"
                : "";

            var psi = new System.Diagnostics.ProcessStartInfo(updater, args)
            {
                WorkingDirectory = dir,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            System.Diagnostics.Process.Start(psi);
            Note = check
                ? "Проверка запущена — откроется окно SiaUpdater."
                : "SiaUpdater открыт.";
        }
        catch (Exception e)
        {
            Note = "Не удалось запустить SiaUpdater: " + e.Message;
        }
    }
    private void MakeShortcut()
    {
        // Порядок важен: сначала .ico на диске, потом ярлык со ссылкой на него,
        // и только в самом конце — обновление кэша значков Проводника.
        // Если у программы есть свой значок трея (<Программа>Tray.ico), ярлык берёт ЕГО:
        // тогда ярлык и трей выглядят одинаково.
        var tray = SettingsKit.TrayIconPath(Context.ProgramId);

        var ico = System.IO.File.Exists(tray)
            ? tray
            : WriteIcon(SettingsKit.LnkIconFileName(Context.ProgramId));

        Note = ico.Length == 0
            ? Shortcuts.CreateDesktopShortcut(ProgramName)
            : Shortcuts.CreateDesktopShortcut(ProgramName, ico);

        if (ico.Length > 0 && !string.Equals(ico, tray, StringComparison.OrdinalIgnoreCase))
            ShellRefresh.Icons();
    }

    private static Color Parse(string value, string fallback) =>
        Color.TryParse(value, out var c) ? c : Color.Parse(fallback);

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? p = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
}

/// Один круг значка в окне настроек: свой цвет, рамка, толщина и радиус.
public sealed class IconCircleRow : INotifyPropertyChanged
{
    private readonly IconCircle _circle;
    private readonly Action _changed;

    public IconCircleRow(int number, IconCircle circle, Action changed)
    {
        Number = number;
        _circle = circle;
        _changed = changed;
    }

    public int Number { get; }
    public string Title => "Круг " + Number;

    public Color Bg
    {
        get => Color.TryParse(_circle.Bg, out var c) ? c : Colors.White;
        set { _circle.Bg = value.ToString(); Notify(nameof(Bg)); _changed(); }
    }

    public Color Frame
    {
        get => Color.TryParse(_circle.Frame, out var c) ? c : Color.Parse("#003BB8");
        set { _circle.Frame = value.ToString(); Notify(nameof(Frame)); _changed(); }
    }

    public double W
    {
        get => _circle.W;
        set { _circle.W = Math.Round(Math.Clamp(value, 0, 12)); Notify(nameof(W)); Notify(nameof(WText)); _changed(); }
    }

    public string WText => $"Толщина рамки: {_circle.W:0}  (0–12)";

    public double R
    {
        get => _circle.R;
        set { _circle.R = Math.Round(Math.Clamp(value, 0, 32)); Notify(nameof(R)); Notify(nameof(RText)); _changed(); }
    }

    public string RText => $"Радиус: {_circle.R:0}  (0–32)";

    public void Detach() { }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// Плитка галереи значков: «Стандарт» или готовый значок из набора.
public sealed class GalleryTile : INotifyPropertyChanged
{
    private bool _selected;
    private Avalonia.Media.Imaging.Bitmap? _bitmap;

    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public string IcoPath { get; init; } = "";

    public Avalonia.Media.Imaging.Bitmap? Bitmap
    {
        get => _bitmap;
        set { _bitmap = value; Notify(nameof(Bitmap)); }
    }

    public bool IsSelected
    {
        get => _selected;
        set { _selected = value; Notify(nameof(IsSelected)); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
