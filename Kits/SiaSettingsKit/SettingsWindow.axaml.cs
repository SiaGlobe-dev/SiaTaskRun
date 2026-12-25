/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using SiaSettingsKit.Views;

namespace SiaSettingsKit;

/// Общее окно настроек: всегда на весь экран, модальное, данные — из SettingsViewModel.
public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _vm;
    private readonly List<(string Title, Func<Control> Build)> _tabs = new();
    private readonly Dictionary<int, Control> _built = new();

    /// Конструктор без параметров — для загрузчика XAML (иначе AVLN3001).
    public SettingsWindow() : this(new SettingsContext())
    {
    }

    public SettingsWindow(SettingsContext context)
    {
        AvaloniaXamlLoader.Load(this);

        _vm = new SettingsViewModel(context);
        DataContext = _vm;

        SettingsKit.EnsureStyles(this);
        UpdateLook();

        this.FindControl<TextBlock>("TitleText")!.Text = "Настройки";
        this.FindControl<TextBlock>("SubtitleText")!.Text = string.IsNullOrWhiteSpace(context.Version)
            ? context.ProgramName
            : $"{context.ProgramName} · версия {context.Version}";
        Title = $"{context.ProgramName} — настройки";

        BuildTabList();

        var list = this.FindControl<ListBox>("TabsList")!;
        list.ItemsSource = _tabs.ConvertAll(t => t.Title);
        list.SelectionChanged += (_, _) => ShowTab(list.SelectedIndex);
        list.SelectedIndex = 0;

        this.FindControl<Button>("SaveButton")!.Click += (_, _) => { _vm.Commit(); Close(); };
        this.FindControl<Button>("CancelButton")!.Click += (_, _) => { _vm.Rollback(); Close(); };

        // Своего системного заголовка нет: закрыть без сохранения можно «Отменить» или Esc.
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape)
            {
                _vm.Rollback();
                Close();
            }
        };

        _vm.PropertyChanged += (_, e) =>
        {
            // Любое изменение оформления сразу применяем к окну: иначе ползунки во вкладке выглядят старыми.
            UpdateLook();
        };
    }

    private void UpdateLook()
    {
        Resources["UiFontSize"] = _vm.UiFontSize;
        Resources["TitleFontSize"] = _vm.TitleFontSize;
        Resources["TextBrush"] = SettingsKit.Brush(SettingsKit.Current.TextColor, "#0F2340");
        Resources["BgBrush"] = SettingsKit.Brush(SettingsKit.Current.BackgroundColor, "#F2F5FA");
        SettingsKit.ApplyToWindow(this, SettingsKit.Current);
    }

    private void BuildTabList()
    {
        _tabs.Add(("Общее", () => new GeneralView()));
        _tabs.Add(("Оформление", () => new AppearanceView()));
        _tabs.Add(("Ползунки", () => new SlidersView()));
        _tabs.Add(("Обновление", () => new UpdateView()));
        _tabs.Add(("Ярлык и Трей", () => new TrayView()));

        // Свои вкладки программы идут перед «О программе»: справка всегда последняя.
        foreach (var tab in _vm.Context.Tabs)
        {
            var t = tab;
            _tabs.Add((t.Title, t.CreateContent));
        }

        _tabs.Add(("О программе", () => new AboutView()));
    }

    private void ShowTab(int index)
    {
        var host = this.FindControl<ContentControl>("TabHost");
        if (host is null || index < 0 || index >= _tabs.Count) return;

        if (!_built.TryGetValue(index, out var content))
        {
            content = _tabs[index].Build();
            content.DataContext = _vm;
            _built[index] = content;
        }
        host.Content = content;
    }
}
