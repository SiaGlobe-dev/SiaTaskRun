/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
namespace SiaSileroKit;

/// Снимок проверок установки: что есть на этом ПК, чего не хватает.
/// Показывается человеку в окне «Голос» четырьмя строками с ✅/❌ (см. §9.1 ТЗ).
public sealed record SileroDiagnostics
{
    /// Выбранный Python (из конфига или найденный в системе). Пусто — не найден.
    public string PythonPath { get; init; } = "";

    /// Версия вида «3.14.0», если Python отвечает.
    public string PythonVersion { get; init; } = "";

    /// Python запускается (проверка `-c "import sys"`).
    public bool PythonRuns { get; init; }

    /// В этом Python есть пакет silero-tts.
    public bool PackagePresent { get; init; }

    /// Движок отвечает на своём порту.
    public bool EngineAlive { get; init; }

    /// Модель, на которой сейчас стоит движок (из /api/info).
    public string EngineModel { get; init; } = "";

    /// Файл модели выбранной модели лежит на диске.
    public bool ModelOnDisk { get; init; }

    /// Размер найденных моделей, МБ.
    public double ModelSizeMb { get; init; }

    /// Первый Python в PATH — если он другой, человек ставил пакет «не в тот» Python.
    public string PythonInPath { get; init; } = "";

    /// Два разных Python на ПК: выбранный и системный.
    public bool TwoPythons { get; init; }

    /// Папка моделей и папка движка — чтобы человек видел, где что лежит.
    public string ModelsDir { get; init; } = "";
    public string EngineDir { get; init; } = "";
    public string CacheDir { get; init; } = "";

    /// Готова ли озвучка целиком: Python + пакет + модель.
    public bool AllReady => PythonRuns && PackagePresent && ModelOnDisk;

    /// Чего не хватает одной строкой — для вывода крупным шрифтом.
    public string Verdict
    {
        get
        {
            if (!PythonRuns) return "Не хватает: Python. Нажмите «Скачать Python».";
            if (!PackagePresent) return "Не хватает: пакет голоса Silero. Нажмите «Установить голос».";
            if (!ModelOnDisk) return "Не хватает: модель голоса. Она скачается при первой озвучке.";
            return "Всё готово — голос будет говорить.";
        }
    }
}
