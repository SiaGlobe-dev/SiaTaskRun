/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using SiaTaskRun.ViewModels;

namespace SiaTaskRun.Services;

/// Свой HTTP/JSON API программы: состояние, список дел, запуск по кнопке.
public sealed class ApiServer
{
    private readonly MainViewModel _vm;
    private readonly int _port;
    private HttpListener? _listener;

    public ApiServer(MainViewModel vm, int port)
    {
        _vm = vm;
        _port = port;
    }

    public void Start()
    {
        try
        {
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://127.0.0.1:{_port}/");
            _listener.Start();
            _ = Task.Run(LoopAsync);
            _vm.Append($"API: http://127.0.0.1:{_port}/api/state");
        }
        catch (Exception e)
        {
            _vm.Append("API не поднялся: " + e.Message);
        }
    }

    private async Task LoopAsync()
    {
        while (_listener is { IsListening: true })
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync().ConfigureAwait(false); }
            catch { break; }

            _ = Task.Run(() => Handle(ctx));
        }
    }

    private void Handle(HttpListenerContext ctx)
    {
        try
        {
            var path = ctx.Request.Url?.AbsolutePath ?? "/";
            var query = ctx.Request.Url?.Query ?? "";
            var id = QueryValue(query, "id");

            object payload;
            switch (path)
            {
                case "/api/version":
                    payload = new { program = _vm.ProgramName, version = _vm.Version };
                    break;

                case "/api/state":
                    payload = new
                    {
                        program = _vm.ProgramName,
                        version = _vm.Version,
                        tasks = _vm.TotalCount,
                        active = _vm.ActiveCount,
                        volume = _vm.Volume
                    };
                    break;

                case "/api/tasks":
                    payload = _vm.Rows.Select(r => new
                    {
                        id = r.Id,
                        title = r.Title,
                        enabled = r.Enabled,
                        when = r.WhenLabel,
                        next_run = r.Rt.NextRun?.ToString("yyyy-MM-dd HH:mm:ss"),
                        status = r.Status,
                        reminder = r.Rt.ReminderActive,
                        last = r.LastMessage
                    }).ToArray();
                    break;

                case "/api/run":
                {
                    var row = _vm.Rows.FirstOrDefault(r => r.Id == id);
                    if (row is null)
                    {
                        Write(ctx, 404, new { ok = false, error = "нет такого дела" });
                        return;
                    }
                    // Действия задачи трогают интерфейс — выполняем в потоке окна.
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => _vm.RunNow(row));
                    payload = new { ok = true, ran = row.Id };
                    break;
                }

                case "/api/voice/install":
                    // Ставит пакет silero-tts в тот Python, которым работает программа.
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => _vm.InstallVoicePackage());
                    payload = new { ok = true, message = "установка запущена — ход виден в журнале" };
                    break;

                case "/api/voice/state":
                    // Проверка голоса без мышки: Python, пакет, движок, модель — как в окне «Голос».
                    payload = _vm.VoiceStateAsync().GetAwaiter().GetResult();
                    break;

                case "/api/voice/window":
                    // Открыть окно «Голос» так же, как иконкой 🎤 в шапке (удобно для проверки глазами).
                    // Вызов синхронный: ответ должен показать окно уже открытым.
                    Avalonia.Threading.Dispatcher.UIThread.Invoke(() => _vm.OpenVoiceWindowForTest());
                    payload = new { ok = true, message = "окно «Голос» открыто", windows = _vm.WindowListForTest() };
                    break;

                case "/api/window":
                    // Показать окно программы (директива 6): так делает вторая копия и проверка без мышки.
                    Avalonia.Threading.Dispatcher.UIThread.Invoke(() => _vm.RequestShowWindow());
                    payload = new { ok = true, message = "окно показано" };
                    break;

                case "/api/voice/windows":
                    payload = new { windows = _vm.WindowListForTest() };
                    break;

                case "/api/plan/reset":
                {
                    var row = _vm.Rows.FirstOrDefault(r => r.Id == id);
                    if (row is null)
                    {
                        Write(ctx, 404, new { ok = false, error = "нет такого дела" });
                        return;
                    }
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => _vm.ResetToPlan(row));
                    payload = new { ok = true, reset = row.Id };
                    break;
                }

                case "/api/edit/open":
                {
                    var row = _vm.Rows.FirstOrDefault(r => r.Id == id);
                    if (row is null)
                    {
                        Write(ctx, 404, new { ok = false, error = "нет такого дела" });
                        return;
                    }
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => _vm.BeginEdit(row));
                    payload = new { ok = true, opened = row.Id };
                    break;
                }

                case "/api/edit/cancel":
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => _vm.CancelDraft());
                    payload = new { ok = true };
                    break;

                case "/api/selftest/edit":
                {
                    var row = _vm.Rows.FirstOrDefault(r => r.Id == id);
                    if (row is null)
                    {
                        Write(ctx, 404, new { ok = false, error = "нет такого дела" });
                        return;
                    }
                    // Форма живёт в потоке окна — проверку выполняем там же.
                    // Необязательный time=HH:mm — проверка правки времени (журнал изменений).
                    var newTime = QueryValue(query, "time");
                    payload = Avalonia.Threading.Dispatcher.UIThread.Invoke(() => _vm.SelfTestEdit(row, newTime));
                    break;
                }

                case "/api/log":
                    payload = new { text = _vm.JournalText };
                    break;

                default:
                    Write(ctx, 404, new { ok = false, error = "нет такого метода" });
                    return;
            }

            Write(ctx, 200, payload);
        }
        catch (Exception e)
        {
            try { Write(ctx, 500, new { ok = false, error = e.Message }); } catch { }
        }
    }

    private static string QueryValue(string query, string key)
    {
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length == 2 && kv[0].Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(kv[1]);
            }
        }
        return "";
    }

    private static void Write(HttpListenerContext ctx, int code, object payload)
    {
        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
        var bytes = Encoding.UTF8.GetBytes(json);
        ctx.Response.StatusCode = code;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        ctx.Response.ContentLength64 = bytes.Length;
        ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
        ctx.Response.OutputStream.Close();
    }

    public void Stop()
    {
        try { _listener?.Stop(); } catch { }
    }
}
