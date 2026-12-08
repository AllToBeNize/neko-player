using System.Globalization;
using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32)]

namespace NekoPlayer;

internal sealed class Mpv : IDisposable
{
    private const string Library = "libmpv-2.dll";
    private const CallingConvention Cdecl = CallingConvention.Cdecl;
    private const int FormatFlag = 3;
    private const int FormatDouble = 5;
    private IntPtr handle;

    internal Mpv(IntPtr parent, bool headless = false, AudioPreferences? audio = null)
    {
        handle = mpv_create();
        if (handle == IntPtr.Zero)
            throw new InvalidOperationException("无法创建播放内核。");
        try
        {
            SetOption("config", "no");
            SetOption("rebase-start-time", "yes");
            SetOption("idle", "yes");
            SetOption("keep-open", "yes");
            SetOption("input-default-bindings", "no");
            SetOption("input-vo-keyboard", "no");
            SetOption("osc", "no");
            SetOption("osd-level", "0");
            SetOption("framedrop", "no");
            SetOption("hwdec", headless ? "no" : "auto-safe");
            if (audio is not null)
            {
                SetOption("volume", audio.Volume.ToString(CultureInfo.InvariantCulture));
                SetOption("mute", audio.Muted ? "yes" : "no");
            }
            if (headless)
            {
                SetOption("vo", "null");
                SetOption("ao", "null");
            }
            else
            {
                SetOption("wid", unchecked((uint)parent.ToInt64()).ToString(CultureInfo.InvariantCulture));
            }
            Check(mpv_initialize(handle));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void SetOption(string name, string value) => Check(mpv_set_option_string(handle, name, value));

    internal void Set(string name, string value) => Check(mpv_set_property_string(handle, name, value));

    internal double? Number(string name) =>
        mpv_get_property_double(handle, name, FormatDouble, out double value) >= 0 &&
        double.IsFinite(value) ? value : null;

    internal bool Flag(string name) => mpv_get_property_flag(handle, name, FormatFlag, out int value) >= 0
        && value != 0;

    internal void Command(params string[] arguments)
    {
        var pointers = new IntPtr[arguments.Length + 1];
        try
        {
            for (int i = 0; i < arguments.Length; i++)
                pointers[i] = Marshal.StringToCoTaskMemUTF8(arguments[i]);
            Check(mpv_command(handle, pointers));
        }
        finally
        {
            foreach (IntPtr pointer in pointers)
                Marshal.FreeCoTaskMem(pointer);
        }
    }

    internal void Seek(double position) =>
        Command("seek", Math.Max(position, 0).ToString("R", CultureInfo.InvariantCulture), "absolute+exact");

    internal (MpvEvent Kind, int EndError) ReadEvent()
    {
        Event value = Marshal.PtrToStructure<Event>(mpv_wait_event(handle, 0));
        // The first two members of mpv_event_end_file are the reason and error.
        int error = value.Kind == MpvEvent.EndFile && value.Data != IntPtr.Zero
            ? Marshal.ReadInt32(value.Data, sizeof(int)) : 0;
        return (value.Kind, error);
    }

    internal static string ErrorText(int result) =>
        Marshal.PtrToStringUTF8(mpv_error_string(result)) ?? result.ToString(CultureInfo.InvariantCulture);

    private static void Check(int result)
    {
        if (result < 0)
            throw new InvalidOperationException(ErrorText(result));
    }

    public void Dispose()
    {
        if (handle == IntPtr.Zero)
            return;
        mpv_terminate_destroy(handle);
        handle = IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Event
    {
        public MpvEvent Kind;
        public int Error;
        public ulong ReplyUserdata;
        public IntPtr Data;
    }

    [DllImport(Library, CallingConvention = Cdecl)]
    private static extern IntPtr mpv_create();

    [DllImport(Library, CallingConvention = Cdecl)]
    private static extern int mpv_initialize(IntPtr context);

    [DllImport(Library, CallingConvention = Cdecl)]
    private static extern void mpv_terminate_destroy(IntPtr context);

    [DllImport(Library, CallingConvention = Cdecl)]
    private static extern IntPtr mpv_wait_event(IntPtr context, double timeout);

    [DllImport(Library, CallingConvention = Cdecl)]
    private static extern IntPtr mpv_error_string(int error);

    [DllImport(Library, CallingConvention = Cdecl)]
    private static extern int mpv_command(IntPtr context, [In] IntPtr[] arguments);

    [DllImport(Library, CallingConvention = Cdecl)]
    private static extern int mpv_set_option_string(IntPtr context,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

    [DllImport(Library, CallingConvention = Cdecl)]
    private static extern int mpv_set_property_string(IntPtr context,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

    [DllImport(Library, EntryPoint = "mpv_get_property", CallingConvention = Cdecl)]
    private static extern int mpv_get_property_double(IntPtr context,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int format, out double value);

    [DllImport(Library, EntryPoint = "mpv_get_property", CallingConvention = Cdecl)]
    private static extern int mpv_get_property_flag(IntPtr context,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int format, out int value);
}

internal enum MpvEvent
{
    None = 0, EndFile = 7, FileLoaded = 8, Seek = 20, PlaybackRestart = 21
}
