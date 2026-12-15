// Sound switching for TV Game Mode.
// Windows has no official call for changing the default output, so this uses
// IPolicyConfig, the same internal interface the Windows sound settings use.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

public static class TvAudio
{
    const int Render = 0, Active = 1, DisplayAudio = 9;
    const int Roles = 3; // general, multimedia, communications

    public class Output
    {
        public string Id;
        public string Name;
        public bool IsDisplay;
    }

    public static List<Output> ActiveOutputs()
    {
        List<Output> result = new List<Output>();
        IMMDeviceCollection devices;
        if (Enumerator().EnumAudioEndpoints(Render, Active, out devices) != 0) return result;
        int count;
        devices.GetCount(out count);
        for (int i = 0; i < count; i++)
        {
            IMMDevice device;
            string id;
            IPropertyStore properties;
            if (devices.Item(i, out device) != 0 || device.GetId(out id) != 0 || device.OpenPropertyStore(0, out properties) != 0) continue;
            object form = Read(properties, "1da5d803-d492-4edd-8c23-e0c0ffee7f0e", 0);
            result.Add(new Output
            {
                Id = id,
                Name = Read(properties, "a45c254e-df1c-4efd-8020-67d146a850e0", 2) as string ?? "",
                IsDisplay = form is uint && (uint)form == DisplayAudio
            });
        }
        return result;
    }

    // A screen's sound output carries the screen's own name, e.g. "HISENSE".
    public static string FindTv(string tvName, List<string> otherScreens)
    {
        List<Output> unclaimed = new List<Output>();
        foreach (Output output in ActiveOutputs())
        {
            if (!output.IsDisplay) continue;
            if (SameName(output.Name, tvName)) return output.Id;
            if (!otherScreens.Exists(delegate(string other) { return SameName(output.Name, other); })) unclaimed.Add(output);
        }
        // No name match: only safe to guess when a single screen output is left over.
        return unclaimed.Count == 1 ? unclaimed[0].Id : null;
    }

    static bool SameName(string a, string b)
    {
        return a != "" && b != "" && (a.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0 || b.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0);
    }

    public static string[] Defaults()
    {
        string[] ids = new string[Roles];
        for (int role = 0; role < Roles; role++)
        {
            IMMDevice device;
            string id;
            ids[role] = Enumerator().GetDefaultAudioEndpoint(Render, role, out device) == 0 && device.GetId(out id) == 0 ? id : "";
        }
        return ids;
    }

    // The outputs to go back to. Windows may have already moved the sound to the TV
    // when it was plugged in, so the last known PC outputs are kept in a file.
    public static string[] PcDefaults(string tvId, string memoryFile)
    {
        string[] ids = Defaults();
        string[] remembered = new string[0];
        try { if (File.Exists(memoryFile)) remembered = File.ReadAllLines(memoryFile); } catch (Exception) { }

        for (int role = 0; role < Roles; role++)
        {
            if (ids[role] != "" && ids[role] != tvId) continue;
            ids[role] = role < remembered.Length && remembered[role] != tvId ? remembered[role] : "";
            if (ids[role] != "") continue;
            // Nothing remembered yet: use what another role (such as calls) still uses on the PC.
            ids[role] = Array.Find(Defaults(), delegate(string id) { return id != "" && id != tvId; }) ?? "";
            if (ids[role] != "") continue;
            Output other = ActiveOutputs().Find(delegate(Output o) { return o.Id != tvId && !o.IsDisplay; });
            if (other != null) ids[role] = other.Id;
        }
        try { File.WriteAllLines(memoryFile, ids); } catch (Exception) { }
        return ids;
    }

    // Retries for up to 4 seconds, as outputs can vanish briefly while displays change.
    public static bool Use(string[] ids)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            if (attempt > 0) Thread.Sleep(400);
            string[] now = Defaults();
            bool done = true;
            for (int role = 0; role < Roles; role++)
            {
                if (ids[role] == "" || ids[role] == now[role]) continue;
                done = false;
                ((IPolicyConfig)new PolicyConfigClient()).SetDefaultEndpoint(ids[role], role);
            }
            if (done) return true;
        }
        return false;
    }

    static IMMDeviceEnumerator Enumerator()
    {
        return (IMMDeviceEnumerator)new MMDeviceEnumerator();
    }

    static object Read(IPropertyStore store, string format, int id)
    {
        PropertyKey key = new PropertyKey { Format = new Guid(format), Id = id };
        PropVariant value;
        if (store.GetValue(ref key, out value) != 0) return null;
        object result = null;
        if (value.Type == 31) result = Marshal.PtrToStringUni(value.Pointer);
        else if (value.Type == 19) result = (uint)(value.Pointer.ToInt64() & 0xFFFFFFFF);
        PropVariantClear(ref value);
        return result;
    }

    [DllImport("ole32.dll")]
    static extern int PropVariantClear(ref PropVariant value);

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey { public Guid Format; public int Id; }

    [StructLayout(LayoutKind.Sequential)]
    struct PropVariant { public ushort Type; ushort r1, r2, r3; public IntPtr Pointer; IntPtr extra; }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumerator { }

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    class PolicyConfigClient { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, out IntPtr result);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    // Only SetDefaultEndpoint is used; the rest keep its position in the interface.
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat();
        [PreserveSig] int GetDeviceFormat();
        [PreserveSig] int ResetDeviceFormat();
        [PreserveSig] int SetDeviceFormat();
        [PreserveSig] int GetProcessingPeriod();
        [PreserveSig] int SetProcessingPeriod();
        [PreserveSig] int GetShareMode();
        [PreserveSig] int SetShareMode();
        [PreserveSig] int GetPropertyValue();
        [PreserveSig] int SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
