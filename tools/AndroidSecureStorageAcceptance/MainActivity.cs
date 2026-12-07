using Android.App;
using Android.OS;
using Android.Widget;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;
using System.Text.Json;

namespace Aurora.AndroidSecureStorageAcceptance;

[Activity(Name = "com.auroralights.securestorageacceptance.MainActivity",
    Label = "Aurora Secure Storage Acceptance", MainLauncher = true, Exported = true)]
public class MainActivity : Activity
{
    private const string Key = "synthetic-acceptance-value";
    private const string Value = "Aurora R8 secure storage acceptance";

    protected override async void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        Platform.Init(this, state);
        var status = new TextView(this) { Text = "Testing isolated encrypted storage..." };
        SetContentView(status);
        string phase = Intent?.GetStringExtra("phase") ?? "write";
        string? error = null;
        try
        {
            using var insets = AndroidX.Core.Graphics.Insets.Of(1, 2, 3, 4);
            if (insets.Left != 1 || insets.Top != 2 || insets.Right != 3 || insets.Bottom != 4)
                throw new InvalidOperationException("AndroidX JNI inset fields changed.");
            if (phase == "write")
            {
                await SecureStorage.Default.SetAsync(Key, Value);
                if (await SecureStorage.Default.GetAsync(Key) != Value)
                    throw new InvalidOperationException("Encrypted write/read failed.");
            }
            else if (phase == "read-delete")
            {
                if (await SecureStorage.Default.GetAsync(Key) != Value)
                    throw new InvalidOperationException("Encrypted value did not survive process restart.");
                if (!SecureStorage.Default.Remove(Key) || await SecureStorage.Default.GetAsync(Key) is not null)
                    throw new InvalidOperationException("Encrypted value removal failed.");
            }
            else throw new ArgumentException("Unknown acceptance phase.");
        }
        catch (Exception ex) { error = ex.ToString(); }
        string report = JsonSerializer.Serialize(new { phase, passed = error is null, error });
        File.WriteAllText(Path.Combine(GetExternalFilesDir(null)!.AbsolutePath, phase + ".json"), report);
        status.Text = error is null ? phase + " passed" : error;
        Android.Util.Log.Info("AuroraSecureStorageQA", report);
    }
}
