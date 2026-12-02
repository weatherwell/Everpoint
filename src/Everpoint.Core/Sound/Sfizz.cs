using System.Runtime.InteropServices;

namespace Everpoint.Core.Sound;

/// <summary>
/// The few functions of the sfizz C API (an SFZ sample player, BSD-2 licence) that Everpoint needs.
/// The native library (libsfizz.dylib / sfizz.dll) ships next to the app; without it sampled tones are simply not offered.
/// </summary>
internal static partial class Sfizz
{
    private const string Lib = "sfizz";

    [LibraryImport(Lib, EntryPoint = "sfizz_create_synth")] internal static partial IntPtr CreateSynth();
    [LibraryImport(Lib, EntryPoint = "sfizz_free")] internal static partial void Free(IntPtr synth);

    [LibraryImport(Lib, EntryPoint = "sfizz_load_string", StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static partial bool LoadString(IntPtr synth, string path, string text);

    [LibraryImport(Lib, EntryPoint = "sfizz_get_num_regions")] internal static partial int RegionCount(IntPtr synth);
    [LibraryImport(Lib, EntryPoint = "sfizz_set_sample_rate")] internal static partial void SetSampleRate(IntPtr synth, float rate);
    [LibraryImport(Lib, EntryPoint = "sfizz_set_samples_per_block")] internal static partial void SetSamplesPerBlock(IntPtr synth, int frames);
    [LibraryImport(Lib, EntryPoint = "sfizz_enable_freewheeling")] internal static partial void EnableFreewheeling(IntPtr synth);
    [LibraryImport(Lib, EntryPoint = "sfizz_send_note_on")] internal static partial void NoteOn(IntPtr synth, int delay, int note, int velocity);
    [LibraryImport(Lib, EntryPoint = "sfizz_send_note_off")] internal static partial void NoteOff(IntPtr synth, int delay, int note, int velocity);
    [LibraryImport(Lib, EntryPoint = "sfizz_send_hd_pitch_wheel")] internal static partial void PitchWheel(IntPtr synth, int delay, float pitch);
    [LibraryImport(Lib, EntryPoint = "sfizz_all_sound_off")] internal static partial void AllSoundOff(IntPtr synth);
    [LibraryImport(Lib, EntryPoint = "sfizz_render_block")] internal static unsafe partial void RenderBlock(IntPtr synth, float** channels, int count, int frames);

    private static bool? _available;

    /// <summary>True when the native library can be loaded on this machine.</summary>
    internal static bool IsAvailable
    {
        get
        {
            if (_available is { } known) return known;
            try
            {
                var synth = CreateSynth();
                Free(synth);
                _available = synth != IntPtr.Zero;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
            {
                _available = false;
            }
            return _available.Value;
        }
    }
}
