using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Media.Control;

namespace FlowDeck;

/// <summary>기본 출력·입력 장치의 볼륨과 음소거를 CoreAudio COM으로 읽고 바꾼다.</summary>
internal sealed class WindowsAudio
{
    private static readonly Guid ClsidMmDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");

    internal bool TryGetPlayback(out int volume)
    {
        volume = 0;
        var read = 0;
        var ok = TryWithEndpoint(0, volumeObject =>
        {
            if (volumeObject.GetMasterVolumeLevelScalar(out var scalar) != 0) return false;
            read = Math.Clamp((int)Math.Round(scalar * 100f, MidpointRounding.AwayFromZero), 0, 100);
            return true;
        });
        if (ok) volume = read;
        return ok;
    }

    internal bool TrySetPlayback(int volume, out string error)
    {
        error = "";
        if (volume is < 0 or > 100)
        {
            error = "볼륨은 0~100 사이여야 합니다.";
            return false;
        }
        var ok = TryWithEndpoint(0, volumeObject =>
        {
            var context = Guid.Empty;
            return volumeObject.SetMasterVolumeLevelScalar(volume / 100f, ref context) == 0;
        });
        if (!ok) error = "기본 출력 장치의 볼륨을 바꾸지 못했습니다.";
        return ok;
    }

    internal bool TryGetMicMuted(out bool muted)=>ReadMute(1,out muted);
    internal bool ReadMute(int flow,out bool muted)
    {
        var value = false;
        var ok = TryWithEndpoint(flow, volumeObject =>
        {
            if (volumeObject.GetMute(out value) != 0) return false;
            return true;
        });
        muted = ok && value;
        return ok;
    }

    internal bool TryToggleMic(out string error)
    {
        error = "";
        var ok = TryWithEndpoint(1, volumeObject =>
        {
            if (volumeObject.GetMute(out var muted) != 0) return false;
            var context = Guid.Empty;
            return volumeObject.SetMute(!muted, ref context) == 0;
        });
        if (!ok) error = "기본 입력 장치의 음소거를 바꾸지 못했습니다.";
        return ok;
    }

    private static bool TryWithEndpoint(int dataFlow, Func<IAudioEndpointVolume, bool> action)
    {
        object? enumeratorObject = null;
        IMMDevice? device = null;
        object? volumeObject = null;
        try
        {
            var type = Type.GetTypeFromCLSID(ClsidMmDeviceEnumerator);
            if (type is null) return false;
            enumeratorObject = Activator.CreateInstance(type);
            if (enumeratorObject is not IMMDeviceEnumerator enumerator) return false;
            if (enumerator.GetDefaultAudioEndpoint(dataFlow, 0, out device) != 0 || device is null) return false;
            var iid = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref iid, 1, IntPtr.Zero, out volumeObject) != 0 || volumeObject is not IAudioEndpointVolume endpoint)
                return false;
            return action(endpoint);
        }
        catch (Exception error) when (error is COMException or InvalidCastException or UnauthorizedAccessException
            or MissingMethodException or EntryPointNotFoundException or PlatformNotSupportedException)
        {
            return false;
        }
        finally
        {
            if (volumeObject is not null) { try { Marshal.ReleaseComObject(volumeObject); } catch { } }
            if (device is not null) { try { Marshal.ReleaseComObject(device); } catch { } }
            if (enumeratorObject is not null) { try { Marshal.ReleaseComObject(enumeratorObject); } catch { } }
        }
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice? device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object? endpoint);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}

/// <summary>Windows SMTC에서 현재 미디어 세션의 재생 여부를 읽는다.</summary>
internal sealed class WindowsMediaState
{
    private readonly object gate = new();
    private GlobalSystemMediaTransportControlsSessionManager? manager;

    internal bool? TryGetPlaying()
    {
        lock (gate)
        {
            try
            {
                if (manager is null)
                {
                    var request = GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                    var task = request.AsTask();
                    if (!task.Wait(TimeSpan.FromSeconds(2))) return null;
                    manager = task.Result;
                }
                var session = manager.GetCurrentSession();
                if (session is null) return false;
                var info = session.GetPlaybackInfo();
                return info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            }
            catch (Exception error) when (error is COMException or AggregateException or TimeoutException
                or InvalidOperationException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
                return null;
            }
        }
    }
}

internal sealed class WindowsActionExecutor : IActionExecutor
{
    private const uint InputKeyboard = 1;
    private const uint KeyEventKeyUp = 0x0002;
    private const uint KeyEventExtendedKey = 0x0001;
    private readonly WindowsAudio audio = new();

    public bool LaunchProgram(string path, out string error)
    {
        error = "";
        try
        {
            if (!Path.IsPathFullyQualified(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                || !File.Exists(path))
            {
                error = "등록된 실행 파일을 찾을 수 없습니다.";
                return false;
            }
            var info = new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(path) ?? "",
            };
            using var process = Process.Start(info);
            if (process is null)
            {
                error = "프로그램을 실행하지 못했습니다.";
                return false;
            }
            return true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception
            or IOException or UnauthorizedAccessException)
        {
            error = "프로그램을 실행하지 못했습니다.";
            return false;
        }
    }

    public bool SendKey(string combination, out string error)
    {
        error = "";
        if (!KeyCombination.TryParse(combination, out var keys))
        {
            error = "지원하지 않는 단축키입니다.";
            return false;
        }
        var inputs = new List<Input>(keys.Count * 2);
        foreach (var key in keys) inputs.Add(KeyInput(key, 0));
        for (var i = keys.Count - 1; i >= 0; i--) inputs.Add(KeyInput(keys[i], KeyEventKeyUp));
        if (!Send(inputs))
        {
            error = "키를 전달하지 못했습니다. 관리자 권한 창에는 보낼 수 없습니다.";
            return false;
        }
        return true;
    }

    public bool Transport(string command, out string error)
    {
        error = "";
        ushort key;
        switch (command)
        {
            case "prev": key = 0xB1; break;
            case "toggle": key = 0xB3; break;
            case "next": key = 0xB0; break;
            case "mute": key = 0xAD; break;
            case "up": key = 0xAF; break;
            case "down": key = 0xAE; break;
            default:
                error = "지원하지 않는 미디어 명령입니다.";
                return false;
        }
        var inputs = new[]
        {
            KeyInput(key, KeyEventExtendedKey),
            KeyInput(key, KeyEventExtendedKey | KeyEventKeyUp),
        };
        if (!Send(inputs))
        {
            error = "미디어 명령을 전달하지 못했습니다.";
            return false;
        }
        return true;
    }

    public bool SetVolume(int value, out string error) => audio.TrySetPlayback(value, out error);

    public bool ToggleMic(out string error) => audio.TryToggleMic(out error);

    private static Input KeyInput(ushort virtualKey, uint flags)
        => new() { Type = InputKeyboard, Union = new InputUnion { Keyboard = new KeyboardInput { VirtualKey = virtualKey, Flags = flags } } };

    private static bool Send(IReadOnlyList<Input> inputs)
    {
        var array = inputs as Input[] ?? inputs.ToArray();
        if (array.Length == 0) return false;
        var sent = Native.SendInput((uint)array.Length, array, Marshal.SizeOf<Input>());
        return sent == array.Length;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputUnion Union;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    private static class Native
    {
        [DllImport("user32.dll", SetLastError = true)]
        internal static extern uint SendInput(uint numberOfInputs, [In] Input[] inputs, int sizeOfInput);
    }
}
