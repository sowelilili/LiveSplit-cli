// The Sound component uses NAudio and the Video component hosts VLC's ActiveX control. Both are backed by the players
// that are commonly installed on Linux and macOS: sounds go through whatever is there, videos through mpv.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace LiveSplit.Compat
{
    public static class ProgramFinder
    {
        public static string Find(params string[] names)
        {
            string[] folders = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator);
            return names.SelectMany(name => folders.Where(x => x.Length > 0).Select(folder => Path.Combine(folder, name))).FirstOrDefault(File.Exists);
        }

        public static Process Start(string program, params string[] arguments)
        {
            // Output must never end up in the middle of the interface.
            var info = new ProcessStartInfo(program, arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                UseShellExecute = false
            };
            var process = Process.Start(info);
            process.OutputDataReceived += (_, _) => { };
            process.ErrorDataReceived += (_, _) => { };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            process.StandardInput.Close();
            return process;
        }
    }
}

namespace NAudio.Wave
{
    using LiveSplit.Compat;

    public class AudioFileReader(string fileName) : IDisposable
    {
        public string FileName { get; } = fileName;
        public float Volume { get; set; } = 1;
        public void Dispose() { }
    }

    public struct WaveOutCapabilities { public string ProductName { get; init; } }

    public class WaveOut : IDisposable
    {
        public static int DeviceCount => 1;
        public static WaveOutCapabilities GetCapabilities(int device) => new() { ProductName = "Default" };
        public int DeviceNumber { get; set; }

        private AudioFileReader reader;
        private Process process;

        public void Init(AudioFileReader reader) => this.reader = reader;

        public void Play()
        {
            string volume = Math.Clamp(reader.Volume, 0, 1).ToString("0.###", CultureInfo.InvariantCulture);
            string percent = ((int)(Math.Clamp(reader.Volume, 0, 1) * 100)).ToString(CultureInfo.InvariantCulture);
            string file = reader.FileName;
            string player = ProgramFinder.Find("mpv", "ffplay", "pw-play", "paplay", "afplay", "aplay")
                ?? throw new FileNotFoundException("No audio player was found. Install mpv, ffmpeg, PipeWire or PulseAudio to hear sounds.");

            process = ProgramFinder.Start(player, Path.GetFileName(player) switch
            {
                "mpv" => ["--no-video", "--no-terminal", "--volume=" + percent, "--", file],
                "ffplay" => ["-nodisp", "-autoexit", "-loglevel", "quiet", "-volume", percent, file],
                "pw-play" => ["--volume=" + volume, file],
                "paplay" => ["--volume=" + (int)(Math.Clamp(reader.Volume, 0, 1) * 65536), file],
                "afplay" => ["-v", volume, file],
                _ => ["-q", file]
            });
        }

        public void Stop()
        {
            try
            {
                process?.Kill();
            }
            catch (InvalidOperationException) { }

            process = null;
        }

        public void Dispose() => Stop();
    }
}

namespace AxAXVLC
{
    using LiveSplit.Compat;

    /// <summary>Controls an mpv window through its JSON IPC.</summary>
    public class AxVLCPlugin2 : AxHost
    {
        private Process process;
        private readonly string socketPath = Path.Combine(Path.GetTempPath(), $"livesplit-mpv-{Environment.ProcessId}-{Guid.NewGuid():N}");
        private string file;
        private double volumePercent = 100;

        public Playlist playlist { get; }
        public Input input { get; }
        public Audio audio { get; }
        public Video video { get; } = new();
        public bool Toolbar { get; set; }
        public bool FullscreenEnabled { get; set; }
        public bool Branding { get; set; }

        public AxVLCPlugin2()
        {
            playlist = new Playlist(this);
            input = new Input(this);
            audio = new Audio(this);
        }

        public sealed class Items { internal string Current; public void clear() => Current = null; public int count => Current == null ? 0 : 1; }
        public sealed class Video { public string aspectRatio { get; set; } public string crop { get; set; } }

        public sealed class Playlist(AxVLCPlugin2 owner)
        {
            public Items items { get; } = new();
            public int add(string mrl) => add(mrl, null, null);
            public int add(string mrl, object name, object options)
            {
                items.Current = owner.file = Uri.TryCreate(mrl, UriKind.Absolute, out Uri uri) && uri.IsFile ? uri.LocalPath : mrl;
                return 0;
            }
            public void play() => owner.Play();
            public void pause() => owner.Send("set_property", "pause", true);
            public void togglePause() => owner.Send("cycle", "pause");
            public void stop() => owner.Stop();
            public bool isPlaying => owner.Running;
        }

        public sealed class Input(AxVLCPlugin2 owner)
        {
            /// <summary>In milliseconds.</summary>
            public double time
            {
                get => owner.Get("time-pos") is { } t ? t * 1000 : 0;
                set => owner.Send("seek", Math.Max(0, value / 1000), "absolute+exact");
            }
            // 3 is playing, 5 is stopped.
            public int state => owner.Running ? 3 : 5;
            public double length => (owner.Get("duration") ?? 0) * 1000;
        }

        public sealed class Audio(AxVLCPlugin2 owner)
        {
            public bool mute { get; set; }
            public int Volume { get => volume; set => volume = value; }
            public int volume
            {
                get => (int)owner.volumePercent;
                set { owner.volumePercent = value; owner.Send("set_property", "volume", value); }
            }
        }

        private bool Running => process is { HasExited: false };

        private void Play()
        {
            if (Running)
            {
                Send("set_property", "pause", false);
                return;
            }

            if (!File.Exists(file))
            {
                return;
            }

            string mpv = ProgramFinder.Find("mpv") ?? throw new FileNotFoundException("The Video component needs mpv to be installed.");
            process = ProgramFinder.Start(mpv, "--no-terminal", "--force-window=yes", "--title=LiveSplit Video", "--keep-open=yes",
                "--volume=" + volumePercent.ToString(CultureInfo.InvariantCulture), "--input-ipc-server=" + socketPath, "--", file);
        }

        private void Stop()
        {
            try
            {
                process?.Kill();
            }
            catch (InvalidOperationException) { }

            process = null;
            File.Delete(socketPath);
        }

        private double? Get(string property)
            => Send("get_property", property) is { } reply && reply.TryGetProperty("data", out JsonElement data) && data.ValueKind == JsonValueKind.Number
                ? data.GetDouble() : null;

        private JsonElement? Send(params object[] command)
        {
            if (!Running)
            {
                return null;
            }

            // Right after starting, mpv needs a moment until it listens.
            for (int attempt = 0; attempt < 20; attempt++)
            {
                try
                {
                    using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) { ReceiveTimeout = 200 };
                    socket.Connect(new UnixDomainSocketEndPoint(socketPath));
                    using var stream = new NetworkStream(socket);
                    stream.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { command, request_id = 1 }) + "\n"));
                    using var reader = new StreamReader(stream);
                    while (reader.ReadLine() is { } line)
                    {
                        JsonElement reply = JsonDocument.Parse(line).RootElement;
                        if (reply.TryGetProperty("request_id", out _))
                        {
                            return reply;
                        }
                    }

                    return null;
                }
                catch (SocketException)
                {
                    System.Threading.Thread.Sleep(25);
                }
                catch (IOException)
                {
                    return null;
                }
            }

            return null;
        }

        protected override void Dispose(bool disposing)
        {
            Stop();
            base.Dispose(disposing);
        }
    }
}

namespace System.Windows.Forms
{
    public abstract class AxHost : Control, ISupportInitialize
    {
        public sealed class State { }
        public State OcxState { get; set; }
        public void BeginInit() { }
        public void EndInit() { }
    }
}
