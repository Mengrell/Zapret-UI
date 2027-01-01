namespace Zapret;

internal static class WebAssets
{
    // WebView2 получает одну автономную страницу. Общие определения идут до кода запуска.
    static readonly string[] Scripts =
    [
        "state", "components", "bridge", "pages.overview", "pages.settings",
        "pages.tools", "pages.updates", "animation", "app"
    ];

    static string Read(string name)
    {
        using var stream = typeof(WebAssets).Assembly.GetManifestResourceStream("Zapret.Web." + name)
            ?? throw new InvalidDataException($"Не найден ресурс интерфейса {name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    internal static string Render() => Read("index.html")
        .Replace("/*STYLE*/", Read("style.css"))
        .Replace("/*SCRIPT*/", string.Join("\n;\n", Scripts.Select(name => Read(name + ".js"))));
}
