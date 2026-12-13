using Microsoft.JSInterop;

namespace Dentology.Client.Shared;

/// <summary>Hands bytes to the browser as a file download (dentology.saveFile in index.html).</summary>
public static class BrowserFiles
{
    public const string SaveFunction = "dentology.saveFile";

    public static ValueTask SaveAsync(IJSRuntime js, string fileName, string contentType, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(js);
        return js.InvokeVoidAsync(SaveFunction, fileName, contentType, content);
    }
}
