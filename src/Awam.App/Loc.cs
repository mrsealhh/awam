using System.Globalization;
using Awam.Core;
using AwAUI.UI;

namespace Awam.App;

/// <summary>
/// Reactive UI localization wrapper. Reading <see cref="T"/> / <see cref="Current"/> uses <see cref="State{T}"/>,
/// so every component that renders localized text automatically rebuilds when the language changes.
/// </summary>
public static class Loc
{
    // Localization is process-global; do not pin it to whichever UI thread happened to touch Loc first.
    public static State<AppLanguage> LanguageState { get; } = CreateLanguageState();

    static State<AppLanguage> CreateLanguageState()
    {
        var previousThread = Reactive.CurrentThreadDispatcher;
        var previousDefault = Reactive.DefaultDispatcher;
        Reactive.CurrentThreadDispatcher = null;
        Reactive.DefaultDispatcher = null;
        try
        {
            return new State<AppLanguage>(Localizer.Current);
        }
        finally
        {
            Reactive.CurrentThreadDispatcher = previousThread;
            Reactive.DefaultDispatcher = previousDefault;
        }
    }

    public static AppLanguage Current => LanguageState.Value;

    public static void Set(AppLanguage language)
    {
        Localizer.SetLanguage(language);
        LanguageState.Value = language;
    }

    public static string T(string zh) => Localizer.Translate(LanguageState.Value, zh);

    public static string F(string zhTemplate, params object?[] args)
    {
        string format = Localizer.Translate(LanguageState.Value, zhTemplate);
        return args.Length == 0 ? format : string.Format(CultureInfo.InvariantCulture, format, args);
    }
}
