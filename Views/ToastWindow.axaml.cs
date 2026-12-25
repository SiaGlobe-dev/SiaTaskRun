/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace SiaTaskRun.Views;

/// Своя плашка-уведомление: правый нижний угол, поверх панели задач, без захвата фокуса.
public partial class ToastWindow : Window
{
    private static readonly List<ToastWindow> Open = new();
    private DispatcherTimer? _timer;

    /// Дело, о котором плашка говорит: по нему её и закрываем после «По плану»/«Хватит».
    private string _tag = "";
    private Action? _onPlan;
    private Action? _onSnooze;

    public ToastWindow()
    {
        AvaloniaXamlLoader.Load(this);
        // Высота окончательно складывается после переноса строк. Каждое изменение
        // размера переставляет плашку над панелью задач, не давая низу уехать за экран.
        Opened += (_, _) => SchedulePlacement();
        SizeChanged += (_, _) => SchedulePlacement();
    }

    /// Множитель размера: 1 — прежняя маленькая плашка. По умолчанию — в два раза крупнее,
    /// чтобы дедушка читал текст не щурясь.
    private double _scale = 2.0;

    /// Применить множитель к надписям и ширине окна из настроек.
    /// Высота всегда автоматическая: жёсткая Height обрезала длинные ответы скриптов.
    private void ApplyScale(double scale, double width)
    {
        _scale = Math.Clamp(scale, 1.0, 3.0);

        // Базовая ширина (840 DIP) умножается на «Масштаб плашки». На широком
        // мониторе и при 125–150 % DPI не выпускаем окно за рабочую область.
        var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
        var area = screen?.WorkingArea ?? new PixelRect(0, 0, 1920, 1080);
        var scaling = screen?.Scaling is > 0 ? screen.Scaling : 1.0;
        var maxWidth = Math.Max(400, area.Width / scaling - 32);
        Width = Math.Clamp(width, 400, Math.Min(1800, maxWidth));
        SizeToContent = SizeToContent.Height;
        Height = double.NaN;

        // Значок — в поле Viewbox: эмодзи не срезается сверху, размер поля растим вместе с плашкой.
        if (this.FindControl<Viewbox>("IconBox") is { } iconBox)
        {
            iconBox.Width = 38 * _scale;
            iconBox.Height = 38 * _scale;
        }
        if (this.FindControl<TextBlock>("TitleText") is { } title) title.FontSize = 20 * _scale;
        if (this.FindControl<TextBlock>("BodyText") is { } body) body.FontSize = 18 * _scale;
        if (this.FindControl<Button>("CloseButton") is { } close)
        {
            close.Width = 36 * _scale;
            close.Height = 36 * _scale;
        }
        // Отступы растут вместе с масштабом. Скругление — из ресурса FlCardRadius
        // активной темы: в VECTRA-9 это ноль, как и у всех карточек. Верхний и
        // нижний отступы одинаковы, поэтому последняя строка не прилипает к рамке.
        if (this.FindControl<Border>("Plate") is { } plate)
        {
            double padX = 16 * _scale;
            double padY = 12 * _scale;
            plate.Padding = new Thickness(padX, padY, padX, padY);
        }

        if (this.FindControl<TextBlock>("CloseGlyph") is { } glyph)
        {
            glyph.FontSize = 18 * _scale;
            glyph.LineHeight = 18 * _scale;
        }

        // Кнопки по делу растут вместе с плашкой, иначе на крупном тексте они как спички.
        if (this.FindControl<TextBlock>("PlanGlyph") is { } planGlyph)
        {
            planGlyph.FontSize = 13 * _scale;
            planGlyph.LineHeight = 15 * _scale;
        }
        if (this.FindControl<TextBlock>("SnoozeGlyph") is { } snoozeGlyph)
        {
            snoozeGlyph.FontSize = 13 * _scale;
            snoozeGlyph.LineHeight = 15 * _scale;
        }
        foreach (var name in new[] { "PlanButton", "SnoozeButton" })
        {
            if (this.FindControl<Button>(name) is { } button)
            {
                button.Padding = new Thickness(9 * _scale, 4 * _scale);
            }
        }
    }

    /// Показать уведомление. Разные дела встают стопкой снизу вверх — так и задумано:
    /// если разом сработали два-три дела, человек видит каждое. А вот по ОДНОМУ И ТОМУ ЖЕ
    /// делу вторая плашка заменяет первую: не дело висеть трём «Балансам» подряд.
    /// Сколько секунд висит — решает человек в редакторе дела («Окно уведомления», по умолчанию 5).
    /// Если передать onPlan/onSnooze — на плашке появятся кнопки «↩ По плану» и «Хватит на час».
    public static void Show(string title, string body, int seconds = 5, double scale = 2.0,
                            double width = 840,
                            string tag = "", Action? onPlan = null, Action? onSnooze = null)
    {
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                // Ту же плашку по этому делу убираем: одна плашка на дело, разные дела — стопкой.
                if (!string.IsNullOrEmpty(tag))
                {
                    foreach (var old in Open.Where(o => o._tag == tag).ToList())
                    {
                        Open.Remove(old);
                        try { old.Close(); } catch { }
                    }
                }

                var toast = new ToastWindow();
                toast._tag = tag;
                toast._onPlan = onPlan;
                toast._onSnooze = onSnooze;
                toast.ApplyScale(scale, width);
                if (toast.FindControl<TextBlock>("TitleText") is { } t) t.Text = title;

                // Тело нужно только тогда, когда оно говорит что-то своё (сумма баланса, ответ скрипта).
                // Если в теле то же самое, что в заголовке, — не повторяем: «Выход гулять с Папой» дважды
                // в одном окне выглядит как ошибка.
                var sameText = string.Equals((body ?? "").Trim(), (title ?? "").Trim(),
                                             StringComparison.OrdinalIgnoreCase);
                if (toast.FindControl<TextBlock>("BodyText") is { } b)
                {
                    b.Text = sameText ? "" : body;
                    b.IsVisible = !sameText;
                }

                var interactive = onPlan is not null || onSnooze is not null;
                if (toast.FindControl<StackPanel>("ActionsPanel") is { } actions)
                {
                    actions.IsVisible = interactive;
                    if (toast.FindControl<Button>("PlanButton") is { } planBtn) planBtn.IsVisible = onPlan is not null;
                    if (toast.FindControl<Button>("SnoozeButton") is { } snoozeBtn) snoozeBtn.IsVisible = onSnooze is not null;
                }

                Open.Add(toast);
                toast.Closed += (_, _) =>
                {
                    Open.Remove(toast);
                    SchedulePlacement();
                };
                toast.Show();
                // Высота SizeToContent становится известна после раскладки. Ставим
                // плашку над панелью задач и повторяем это на каждый SizeChanged.
                SchedulePlacement();

                // Сколько висит — ровно столько, сколько задал человек (0 — берём 5 по умолчанию).
                var life = seconds > 0 ? seconds : 5;
                toast._timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Clamp(life, 1, 300)) };
                toast._timer.Tick += (_, _) =>
                {
                    toast._timer?.Stop();
                    toast.Close();
                };
                toast._timer.Start();
            }
            catch (Exception e)
            {
                LogError("плашка не показалась: " + e);
            }
        });
    }

    /// Закрыть плашки этого дела: после «По плану» или «Хватит на час» они уже не нужны.
    public static void CloseFor(string tag)
    {
        if (string.IsNullOrEmpty(tag)) return;
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var toast in Open.Where(t => t._tag == tag).ToList())
            {
                try { toast.Close(); } catch { }
            }
        });
    }

    private void OnPlan(object? sender, RoutedEventArgs e)
    {
        _timer?.Stop();
        var act = _onPlan;
        Close();
        try { act?.Invoke(); } catch (Exception ex) { LogError("По плану: " + ex); }
    }

    private void OnSnooze(object? sender, RoutedEventArgs e)
    {
        _timer?.Stop();
        var act = _onSnooze;
        Close();
        try { act?.Invoke(); } catch (Exception ex) { LogError("Хватит на час: " + ex); }
    }

    private static void SchedulePlacement()
    {
        var anchor = Open.FirstOrDefault();
        if (anchor is not null)
        {
            Dispatcher.UIThread.Post(anchor.PlaceOpenToasts, DispatcherPriority.Loaded);
        }
    }

    /// <summary>
    /// Все открытые плашки — стопкой снизу вверх от рабочей области монитора.
    /// Низ каждой считается от её фактической высоты, поэтому 3–5 строк текста
    /// увеличивают окно вверх, а не уходят под панель задач.
    /// </summary>
    private void PlaceOpenToasts()
    {
        var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
        var area = screen?.WorkingArea ?? new PixelRect(0, 0, 1920, 1080);
        var scaling = screen?.Scaling is > 0 ? screen.Scaling : 1.0;
        if (area.Width <= 0 || area.Height <= 0) return;

        var margin = (int)Math.Round(16 * scaling);
        var gap = (int)Math.Round(10 * scaling);
        var bottom = (long)area.Y + area.Height - margin;

        // Open хранится в порядке появления: первая плашка — нижняя, новые идут вверх.
        foreach (var toast in Open.ToList())
        {
            if (!toast.IsVisible) continue;
            // До первого прохода раскладки размеров нет — не ставим по догадке:
            // SizeChanged / Opened вызовут пересчёт ещё раз.
            if (toast.Bounds.Width <= 1 || toast.Bounds.Height <= 1) continue;

            var w = (int)Math.Ceiling(toast.Bounds.Width * scaling);
            var h = (int)Math.Ceiling(toast.Bounds.Height * scaling);
            var x = Math.Max(area.X + margin, area.X + area.Width - w - margin);
            var y = (int)(bottom - h);
            if (y < area.Y) y = area.Y;
            toast.Position = new PixelPoint(x, y);
            bottom = (long)y - gap;
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e)
    {
        _timer?.Stop();
        Close();
    }

    private static void LogError(string text)
    {
        try
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "log");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "SiaTaskRun.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {text}{Environment.NewLine}");
        }
        catch { }
    }
}
