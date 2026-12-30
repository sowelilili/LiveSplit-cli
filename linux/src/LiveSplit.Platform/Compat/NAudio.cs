using NLayer;
using NVorbis;
using SDL;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using static SDL.SDL3;

namespace NAudio.Wave
{
    /// <summary>The parts of NAudio the Sound Effects component uses, playing through SDL.</summary>
    public interface IWaveProvider { }
    public enum PlaybackState { Stopped, Playing, Paused }
    public struct WaveOutCapabilities { public string ProductName { get; internal set; } public override readonly string ToString() => ProductName; }

    /// <summary>Decodes a whole file into memory; sound effects are short.</summary>
    public sealed class AudioFileReader : IWaveProvider, IDisposable
    {
        internal readonly float[] Samples;
        internal readonly int Channels, Rate;
        public float Volume { get; set; } = 1;
        public string FileName { get; }
        public TimeSpan TotalTime => TimeSpan.FromSeconds(Samples.Length / (double)Channels / Rate);

        public AudioFileReader(string path)
        {
            FileName = path;
            (Samples, Channels, Rate) = Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".mp3" => Mp3(path),
                ".ogg" => Vorbis(path),
                ".wav" => Wav(path) ?? Ffmpeg(path),
                _ => Ffmpeg(path)
            };
        }

        private static (float[], int, int) Mp3(string path)
        {
            using var file = new MpegFile(path);
            return (ReadAll(file.ReadSamples), file.Channels, file.SampleRate);
        }

        private static (float[], int, int) Vorbis(string path)
        {
            using var file = new VorbisReader(path);
            return (ReadAll(file.ReadSamples), file.Channels, file.SampleRate);
        }

        private static float[] ReadAll(Func<float[], int, int, int> read)
        {
            var all = new List<float>();
            var buffer = new float[16384];
            int n;
            while ((n = read(buffer, 0, buffer.Length)) > 0) all.AddRange(buffer.AsSpan(0, n));
            return [.. all];
        }

        private static (float[], int, int)? Wav(string path)
        {
            byte[] b = File.ReadAllBytes(path);
            if (b.Length < 44 || BinaryPrimitives.ReadUInt32BigEndian(b) != 0x52494646) return null;
            int channels = 0, rate = 0, bits = 0, format = 0;
            for (int p = 12; p + 8 <= b.Length;)
            {
                uint id = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(p));
                int size = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(p + 4));
                p += 8;
                if (size < 0 || p + size > b.Length) size = b.Length - p;
                if (id == 0x666D7420)
                {
                    format = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p));
                    channels = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p + 2));
                    rate = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(p + 4));
                    bits = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p + 14));
                    if (format == 0xFFFE && size >= 26) format = BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p + 24));
                }
                else if (id == 0x64617461 && channels > 0)
                {
                    int step = bits / 8;
                    if (step == 0 || format is not (1 or 3)) return null;
                    var s = new float[size / step];
                    for (int i = 0; i < s.Length; i++)
                    {
                        ReadOnlySpan<byte> v = b.AsSpan(p + (i * step));
                        s[i] = (format, bits) switch
                        {
                            (3, 32) => BinaryPrimitives.ReadSingleLittleEndian(v), (3, 64) => (float)BinaryPrimitives.ReadDoubleLittleEndian(v),
                            (1, 8) => (v[0] - 128) / 128f, (1, 16) => BinaryPrimitives.ReadInt16LittleEndian(v) / 32768f,
                            (1, 24) => ((v[0] << 8 | v[1] << 16 | v[2] << 24) >> 8) / 8388608f, (1, 32) => BinaryPrimitives.ReadInt32LittleEndian(v) / 2147483648f, _ => 0
                        };
                    }
                    return (s, channels, rate);
                }
                p += size + (size & 1);
            }
            return null;
        }

        private static (float[], int, int) Ffmpeg(string path)
        {
            var info = new ProcessStartInfo("ffmpeg") { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string a in (string[])["-v", "quiet", "-i", path, "-f", "f32le", "-ac", "2", "-ar", "48000", "-"]) info.ArgumentList.Add(a);
            try
            {
                using var p = Process.Start(info);
                using var ms = new MemoryStream();
                p.StandardOutput.BaseStream.CopyTo(ms);
                p.WaitForExit();
                if (ms.Length > 0) return (MemoryMarshal.Cast<byte, float>(ms.GetBuffer().AsSpan(0, (int)ms.Length & ~7)).ToArray(), 2, 48000);
            }
            catch (System.ComponentModel.Win32Exception) { }
            throw new NotSupportedException($"Cannot decode {path}. Formats other than MP3, WAV and Ogg Vorbis need ffmpeg.");
        }
        public void Dispose() { }
    }

    public sealed unsafe class WaveOut : IDisposable
    {
        private readonly object sync = new();
        private SDL_AudioStream* stream;
        private AudioFileReader source;
        public int DeviceNumber { get; set; }
        public PlaybackState PlaybackState { get { lock (sync) return stream != null && SDL_GetAudioStreamQueued(stream) > 0 ? PlaybackState.Playing : PlaybackState.Stopped; } }

        private static bool Initialize() => SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO);
        private static SDL_AudioDeviceID[] Devices()
        {
            if (!Initialize()) return [];
            using SDLArray<SDL_AudioDeviceID> d = SDL_GetAudioPlaybackDevices();
            var list = new List<SDL_AudioDeviceID>();
            for (int i = 0; d != null && i < d.Count; i++) list.Add(d[i]);
            return [.. list];
        }
        /// <summary>Device 0 is whatever the desktop currently uses.</summary>
        public static int DeviceCount => Devices().Length + 1;
        public static WaveOutCapabilities GetCapabilities(int device)
        {
            SDL_AudioDeviceID[] d = Devices();
            return new WaveOutCapabilities { ProductName = device <= 0 || device > d.Length ? "Default" : SDL_GetAudioDeviceName(d[device - 1]) };
        }

        public void Init(IWaveProvider provider) => source = (AudioFileReader)provider;

        public void Play()
        {
            lock (sync)
            {
                Release();
                if (!Initialize()) throw new InvalidOperationException("No audio output: " + SDL_GetError());
                SDL_AudioDeviceID[] devices = Devices();
                SDL_AudioDeviceID device = DeviceNumber > 0 && DeviceNumber <= devices.Length ? devices[DeviceNumber - 1] : (SDL_AudioDeviceID)0xFFFFFFFFu;
                var spec = new SDL_AudioSpec { format = SDL_AudioFormat.SDL_AUDIO_F32LE, channels = source.Channels, freq = source.Rate };
                stream = SDL_OpenAudioDeviceStream(device, &spec, null, IntPtr.Zero);
                if (stream == null) throw new InvalidOperationException("Cannot open the audio device: " + SDL_GetError());
                SDL_SetAudioStreamGain(stream, source.Volume);
                fixed (float* p = source.Samples) SDL_PutAudioStreamData(stream, (IntPtr)p, source.Samples.Length * sizeof(float));
                SDL_FlushAudioStream(stream);
                SDL_ResumeAudioStreamDevice(stream);
            }
        }

        public void Stop() { lock (sync) Release(); }
        private void Release() { if (stream != null) SDL_DestroyAudioStream(stream); stream = null; }
        public void Dispose() => Stop();
    }
}
