using MarchingCubes.Features.Map;
using Microsoft.JSInterop;

namespace MarchingCubes.Web;

/// <summary>
/// Browser slot storage backed by localStorage, with file download and upload helpers.
/// </summary>
public sealed class MapBrowserStorage : IMapStorage
{
    readonly IJSInProcessRuntime _js;

    public MapBrowserStorage(IJSInProcessRuntime js)
    {
        _js = js ?? throw new ArgumentNullException(nameof(js));
    }

    public bool TrySave(int slot, ReadOnlySpan<byte> bytes, out string error)
    {
        error = "";
        if (!MapSlots.IsValid(slot))
        {
            error = "Bad slot";
            return false;
        }

        try
        {
            string base64 = Convert.ToBase64String(bytes);
            string result = _js.Invoke<string>("marchingCubesMap.saveSlot", slot, base64) ?? "";
            if (result.Length > 0)
            {
                error = result;
                return false;
            }

            return true;
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
            error = ex.Message;
            return false;
        }
    }

    public bool TryLoad(int slot, out byte[] bytes, out string error)
    {
        bytes = [];
        error = "";
        if (!MapSlots.IsValid(slot))
        {
            error = "Bad slot";
            return false;
        }

        try
        {
            string? base64 = _js.Invoke<string?>("marchingCubesMap.loadSlot", slot);
            if (string.IsNullOrEmpty(base64))
            {
                error = "No map";
                return false;
            }

            bytes = Convert.FromBase64String(base64);
            return true;
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or FormatException)
        {
            error = ex.Message;
            return false;
        }
    }

    public bool Exists(int slot)
    {
        if (!MapSlots.IsValid(slot))
            return false;

        try
        {
            return _js.Invoke<bool>("marchingCubesMap.hasSlot", slot);
        }
        catch (JSException)
        {
            return false;
        }
    }

    public void BeginUpload()
    {
        try
        {
            _js.InvokeVoid("marchingCubesMap.beginPick");
        }
        catch (JSException)
        {
        }
    }

    public bool TryTakeUpload(out byte[] bytes, out string error)
    {
        bytes = [];
        error = "";
        try
        {
            string? base64 = _js.Invoke<string?>("marchingCubesMap.takePicked");
            if (string.IsNullOrEmpty(base64))
                return false;

            bytes = Convert.FromBase64String(base64);
            return true;
        }
        catch (Exception ex) when (ex is JSException or FormatException)
        {
            error = ex.Message;
            return false;
        }
    }

    public void Download(string fileName, ReadOnlySpan<byte> bytes)
    {
        try
        {
            _js.InvokeVoid("marchingCubesMap.download", fileName, Convert.ToBase64String(bytes));
        }
        catch (JSException)
        {
        }
    }
}
