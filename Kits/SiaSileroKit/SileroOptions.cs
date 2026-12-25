/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SiaSileroKit;

/// Данные кита: читаются из config.json программы (блок "voice"), пишутся туда же.
/// Ни один путь и порт не зашит в логику: всё приходит из данных (директивы 2, 30).
public sealed class SileroOptions
{
    /// Имя программы — для подсказок в журнале и заголовка окна.
    public string ProgramId { get; set; } = "SiaProgram";

    /// Папка программы (рядом с EXE): от неё считаются относительные пути.
    public string ProgramDir { get; set; } = AppContext.BaseDirectory;

    /// Путь к config.json программы.
    public string ConfigPath { get; set; } = "";

    public string EngineDir { get; set; } = "voice\\Engine";
    public string ModelsDir { get; set; } = "voice\\Models";

    /// Кэш озвучек — ВНЕ папки voice: голосовая папка целиком едет в архив программы,
    /// а готовые WAV в архиве не нужны (это данные, а не артефакт).
    public string CacheDir { get; set; } = "cache\\voice";

    public int EnginePort { get; set; } = 8111;

    /// Пусто — искать Python в системе (python, python3, py) с проверкой запуска.
    public string Python { get; set; } = "";

    /// Куда ведёт кнопка «Скачать Python» (данные, а не код).
    public string PythonUrl { get; set; } = "https://www.python.org/downloads/windows/";

    public string Speaker { get; set; } = "baya";
    public string Model { get; set; } = "v5_6_ru";
    public int Rate { get; set; } = 48000;

    /// Громкость проигрывания, 0…100.
    public int Volume { get; set; } = 100;

    /// Модель поднята с устаревшей v4 на v5_6 при чтении конфига (сообщаем в журнал).
    public bool ModelUpgraded { get; set; }

    public string EngineDirFull => Abs(EngineDir, "voice\\Engine");
    public string CacheDirFull => Abs(CacheDir, "cache\\voice");
    public string ServePy => Path.Combine(EngineDirFull, "serve.py");

    /// Папка моделей: явный путь, если он на существующем диске; иначе папка рядом с движком.
    public string ModelsDirFull
    {
        get
        {
            var want = Abs(ModelsDir, "");
            if (want.Length == 0) return Path.Combine(Path.GetDirectoryName(EngineDirFull) ?? ProgramDir, "Models");
            try
            {
                var root = Path.GetPathRoot(want);
                if (!string.IsNullOrWhiteSpace(root) && Directory.Exists(root)) return want;
            }
            catch { }
            return Path.Combine(Path.GetDirectoryName(EngineDirFull) ?? ProgramDir, "Models");
        }
    }

    private string Abs(string value, string fallback)
    {
        var v = (value ?? "").Trim();
        if (v.Length == 0) v = fallback;
        if (v.Length == 0) return "";
        try { return Path.IsPathRooted(v) ? v : Path.GetFullPath(Path.Combine(ProgramDir, v)); }
        catch { return v; }
    }

    /// Прочитать блок "voice" из config.json программы. Файла нет — значения по умолчанию.
    public static SileroOptions Load(string programId, string programDir, string? configPath = null)
    {
        var dir = string.IsNullOrWhiteSpace(programDir) ? AppContext.BaseDirectory : programDir;
        var path = string.IsNullOrWhiteSpace(configPath) ? Path.Combine(dir, "config.json") : configPath!;

        var o = new SileroOptions
        {
            ProgramId = string.IsNullOrWhiteSpace(programId) ? "SiaProgram" : programId,
            ProgramDir = dir,
            ConfigPath = path
        };

        try
        {
            if (!File.Exists(path)) return o;
            var text = File.ReadAllText(path, Encoding.UTF8);
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;

            // Порт программы и верхние поля — чтобы не терять совместимость со старыми конфигами.
            if (root.TryGetProperty("python", out var py) && py.ValueKind == JsonValueKind.String && py.GetString() is { Length: > 0 } pyv)
            {
                o.Python = pyv;
            }
            if (root.TryGetProperty("volume", out var vol) && vol.ValueKind == JsonValueKind.Number)
            {
                o.Volume = Math.Clamp(vol.GetInt32(), 0, 100);
            }

            if (!root.TryGetProperty("voice", out var voice) || voice.ValueKind != JsonValueKind.Object)
            {
                return o;
            }

            if (voice.TryGetProperty("engine_port", out var p) && p.ValueKind == JsonValueKind.Number) o.EnginePort = p.GetInt32();
            if (voice.TryGetProperty("engine_dir", out var ed) && ed.GetString() is { Length: > 0 } edv) o.EngineDir = edv;
            if (voice.TryGetProperty("models_dir", out var md) && md.GetString() is { Length: > 0 } mdv) o.ModelsDir = mdv;
            if (voice.TryGetProperty("cache_dir", out var cd) && cd.GetString() is { Length: > 0 } cdv) o.CacheDir = cdv;
            if (voice.TryGetProperty("python", out var vp) && vp.GetString() is { Length: > 0 } vpv) o.Python = vpv;
            if (voice.TryGetProperty("python_url", out var pu) && pu.GetString() is { Length: > 0 } puv) o.PythonUrl = puv;
            if (voice.TryGetProperty("speaker", out var sp) && sp.GetString() is { Length: > 0 } spv) o.Speaker = spv;
            if (voice.TryGetProperty("model", out var mo) && mo.GetString() is { Length: > 0 } mov) o.Model = mov;
            if (voice.TryGetProperty("rate", out var rt) && rt.ValueKind == JsonValueKind.Number) o.Rate = rt.GetInt32();
        }
        catch
        {
            return o;
        }

        // Старые конфиги на других ПК просят у движка v4_ru, хотя по умолчанию он на v5_6.
        // Поднимаем модель сами, чтобы человек не искал причину «другого голоса» (поведение 0.1.64).
        if (o.Model.StartsWith("v4", StringComparison.OrdinalIgnoreCase))
        {
            o.Model = "v5_6_ru";
            o.ModelUpgraded = true;
            o.Save();
        }

        return o;
    }

    /// Записать текущие значения (голос, модель, громкость) в config.json программы.
    /// Остальные поля файла не трогаем: конфиг — не наш.
    public bool Save()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(ConfigPath)) return false;

            JsonObject root;
            if (File.Exists(ConfigPath))
            {
                var text = File.ReadAllText(ConfigPath, Encoding.UTF8);
                root = JsonNode.Parse(text) as JsonObject ?? new JsonObject();
            }
            else
            {
                root = new JsonObject();
            }

            root["volume"] = Volume;

            var voice = root["voice"] as JsonObject;
            if (voice is null)
            {
                voice = new JsonObject();
                root["voice"] = voice;
            }
            voice["engine_port"] = EnginePort;
            voice["engine_dir"] = EngineDir;
            voice["models_dir"] = ModelsDir;
            voice["cache_dir"] = CacheDir;
            voice["python"] = Python;
            voice["python_url"] = PythonUrl;
            voice["speaker"] = Speaker;
            voice["model"] = Model;
            voice["rate"] = Rate;

            var json = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ConfigPath, json, new UTF8Encoding(false));
            return true;
        }
        catch
        {
            return false;
        }
    }
}
