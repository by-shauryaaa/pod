using System.Runtime.InteropServices;
using AgyPet.Controls;

namespace AgyPet.Native;

// A connected speaker, headphone or screen. Name is short enough for the Music card.
public sealed record AudioOutput(string Id, string Name, OutputKind Kind);

// Lists the outputs and makes one of them the PC's default, as the taskbar does.
public static partial class AppAudioVolume
{
    // Bus is how it's connected: "BTHENUM" is Bluetooth, "ROOT" is a program such as FxSound.
    internal sealed record OutputFacts(string Id, string Description, string Device, string Bus, int FormFactor);
    private static readonly Dictionary<string, OutputFacts> Known = new(StringComparer.Ordinal);

    public static IReadOnlyList<AudioOutput> Outputs()
    {
        object? enumeratorObject = null;
        IMMDeviceCollection? devices = null;
        try
        {
            enumeratorObject = AudioDevices.CreateEnumerator();
            if (((IMMDeviceEnumerator)enumeratorObject).EnumAudioEndpoints(0 /* eRender */, 1 /* DEVICE_STATE_ACTIVE */, out devices) != 0 || devices == null) return [];
            devices.GetCount(out uint count);
            var facts = new List<OutputFacts>();
            for (uint i = 0; i < count; i++)
            {
                if (devices.Item(i, out var device) != 0 || device == null) continue;
                try { if (FactsOf(device) is { } f) facts.Add(f); }
                finally { Marshal.ReleaseComObject(device); }
            }
            return Describe(facts);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException) { return []; }
        finally
        {
            if (devices != null) Marshal.ReleaseComObject(devices);
            if (enumeratorObject != null) Marshal.ReleaseComObject(enumeratorObject);
        }
    }

    internal static List<AudioOutput> Describe(IReadOnlyList<OutputFacts> facts)
    {
        // Windows calls every Bluetooth output "Headphones", so those go by their own name.
        static bool Bluetooth(OutputFacts f) => f.Bus.StartsWith("BTH", StringComparison.OrdinalIgnoreCase);
        static bool AddedOn(OutputFacts f) => f.Bus is "ROOT" or "USB" or "SWD";
        var names = facts.Select(f => Bluetooth(f) && f.Device.Length > 0 ? f.Device : f.Description).ToArray();
        foreach (var same in Enumerable.Range(0, names.Length).GroupBy(i => names[i], StringComparer.CurrentCultureIgnoreCase).Where(g => g.Count() > 1).ToList())
        {
            // The PC's own keeps the plain name; the rest go by who made them.
            int own = same.Count(i => !AddedOn(facts[i])) == 1 ? same.First(i => !AddedOn(facts[i])) : -1;
            foreach (int i in same) if (i != own && Maker(facts[i].Device) is { Length: > 0 } maker) names[i] = maker;
        }
        // "Speakers" and "Speakers 2", when even that doesn't tell them apart.
        var seen = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
        for (int i = 0; i < names.Length; i++)
        {
            int n = seen[names[i]] = seen.GetValueOrDefault(names[i]) + 1;
            if (n > 1) names[i] += " " + n;
        }
        return facts.Select((f, i) => new AudioOutput(f.Id, names[i], f.FormFactor switch { 3 or 5 or 6 => OutputKind.Headphones, 9 => OutputKind.Tv, _ => OutputKind.Speaker })).ToList();
    }

    // "FxSound Audio Enhancer" is FxSound, "Qualcomm(R) Aqstic(TM) Audio Adapter Device" is Qualcomm Aqstic.
    private static string Maker(string device)
    {
        string name = device.Replace("(R)", "", StringComparison.OrdinalIgnoreCase).Replace("(TM)", "", StringComparison.OrdinalIgnoreCase).Replace("®", "").Replace("™", "").Trim();
        int audio = name.IndexOf(" Audio", StringComparison.OrdinalIgnoreCase);
        return audio >= 3 ? name[..audio] : name;
    }

    // Names are kept only while Windows reports the same ones, so a rename shows up the next time it's plugged in or pod starts.
    private static OutputFacts? FactsOf(IMMDevice device)
    {
        if (device.GetId(out string? id) != 0 || id == null) return null;
        lock (Known) if (Known.TryGetValue(id, out var known)) return known;
        if (device.OpenPropertyStore(0 /* STGM_READ */, out var store) != 0 || store == null) return null;
        try
        {
            var device_ = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0");
            var facts = new OutputFacts(id, Text(store, device_, 2) is { Length: > 0 } name ? name : "Output", Text(store, new("b3f8fa53-0004-438e-9003-51a46e139bfc"), 6),
                Text(store, device_, 24), Number(store, new("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0));
            lock (Known) Known[id] = facts;
            return facts;
        }
        finally { Marshal.ReleaseComObject(store); }
    }

    private static string Text(IPropertyStore store, Guid format, int number)
    {
        var key = new PropertyKey { FormatId = format, PropertyId = number };
        if (store.GetValue(ref key, out var value) != 0) return "";
        try { return value.Type == 31 /* VT_LPWSTR */ && value.Pointer != 0 ? Marshal.PtrToStringUni(value.Pointer)?.Trim() ?? "" : ""; }
        finally { PropVariantClear(ref value); }
    }

    private static int Number(IPropertyStore store, Guid format, int number)
    {
        var key = new PropertyKey { FormatId = format, PropertyId = number };
        if (store.GetValue(ref key, out var value) != 0) return -1;
        try { return value.Type == 19 /* VT_UI4 */ ? (int)value.Pointer : -1; }
        finally { PropVariantClear(ref value); }
    }

    // Moves the whole PC's sound, except calls. Windows has no documented way to do this; other switchers use the same one.
    public static bool SwitchTo(string deviceId)
    {
        object? policy = null;
        try
        {
            if (Type.GetTypeFromCLSID(new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")) is not { } type || (policy = Activator.CreateInstance(type)) is not IPolicyConfig config) return false;
            return config.SetDefaultEndpoint(deviceId, 0 /* eConsole */) >= 0 & config.SetDefaultEndpoint(deviceId, 1 /* eMultimedia */) >= 0;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException or MissingMethodException or NotSupportedException) { return false; }
        finally { if (policy != null) Marshal.ReleaseComObject(policy); }
    }

    // The volume of one output, or null when it's gone.
    public static int? VolumeOf(string deviceId)
    {
        object? enumeratorObject = null;
        IMMDevice? device = null;
        try
        {
            enumeratorObject = AudioDevices.CreateEnumerator();
            if (((IMMDeviceEnumerator)enumeratorObject).GetDevice(deviceId, out device) != 0 || device == null) return null;
            return Describe(device, appMuted: false).Volume?.Percent;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException) { return null; }
        finally
        {
            if (device != null) Marshal.ReleaseComObject(device);
            if (enumeratorObject != null) Marshal.ReleaseComObject(enumeratorObject);
        }
    }

    // Only SetDefaultEndpoint, the 11th method, is used.
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8(); void _9(); void _10();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int role);
    }
}
