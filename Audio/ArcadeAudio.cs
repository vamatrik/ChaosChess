using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LabApi.Features.Wrappers;
using UnityEngine;
using LabLogger = LabApi.Features.Console.Logger;

namespace ChaosChess.Audio;

public enum ArcadeSfx
{
    Click,
    ChessMove,
    ChessCapture,
    ChessCheck, Message, Invite, Finish,
}

public sealed class StereoRig
{
    public SpeakerToy Left;
    public SpeakerToy Right;
    public byte LeftId;
    public byte RightId;
    private float _lastPlayedAt;

    public void Play(ArcadeSfx sfx, float pan01)
    {
        float now = Time.time;
        if (now - _lastPlayedAt < .025f) return;
        _lastPlayedAt = now;

        ArcadeAudioBank.GetStereoClips(sfx, pan01, out float[] leftClip, out float[] rightClip);
        if (Left != null && !Left.IsDestroyed && leftClip != null)
            Left.Play(leftClip, queue: false, loop: false);
        if (Right != null && !Right.IsDestroyed && rightClip != null)
            Right.Play(rightClip, queue: false, loop: false);
    }

    public void SetVolume(float volume)
    {
        float v = Mathf.Clamp01(volume);
        if (Left != null && !Left.IsDestroyed) Left.Volume = v;
        if (Right != null && !Right.IsDestroyed) Right.Volume = v;
    }

    public void Destroy()
    {
        if (Left != null && !Left.IsDestroyed)
        {
            try { Left.Stop(); Left.Destroy(); } catch { }
        }
        if (Right != null && !Right.IsDestroyed)
        {
            try { Right.Stop(); Right.Destroy(); } catch { }
        }
        Left = null;
        Right = null;
        ArcadeAudioBank.ReleaseControllerId(LeftId);
        ArcadeAudioBank.ReleaseControllerId(RightId);
    }
}

public static class ArcadeAudioBank
{
    private const int SampleRate = 48000;

    private static readonly Dictionary<ArcadeSfx, float[][]> _leftVariants = new Dictionary<ArcadeSfx, float[][]>();
    private static readonly Dictionary<ArcadeSfx, float[][]> _rightVariants = new Dictionary<ArcadeSfx, float[][]>();
    private static readonly HashSet<byte> _usedIds = new HashSet<byte>();
    private static bool _initialized;

    public static string SoundsFolderPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SCP Secret Laboratory", "LabAPI", "configs", "ChaosChess", "Sounds");

    private static readonly Dictionary<ArcadeSfx, string> WavFileNames = new Dictionary<ArcadeSfx, string>
    {
        { ArcadeSfx.Message, "message.wav" },
        { ArcadeSfx.Invite, "invite.wav" },
        { ArcadeSfx.Finish, "finish.wav" },
        { ArcadeSfx.Click, "click.wav" },
        { ArcadeSfx.ChessMove, "chess_move.wav" },
        { ArcadeSfx.ChessCapture, "chess_capture.wav" },
        { ArcadeSfx.ChessCheck, "chess_check.wav" },
    };

    public static void EnsureInitialized()
    {
        if (_initialized)
            return;
        _initialized = true;

        EnsureSoundsDirectoryReadme();

        Bake(ArcadeSfx.Message, Chime(659, 988));
        Bake(ArcadeSfx.Invite, Chime(523, 784, 1047));
        Bake(ArcadeSfx.Finish, Chime(392, 494, 587, 784));
        Bake(ArcadeSfx.Click, GenDualTone(0.065f, 540f, 820f, 0.25f));
        Bake(ArcadeSfx.ChessMove, GenWoodKnock(0.055f, 320f, 0.30f));
        Bake(ArcadeSfx.ChessCapture, GenWoodKnock(0.080f, 440f, 0.36f));
        Bake(ArcadeSfx.ChessCheck, GenDualTone(0.14f, 880f, 1174.66f, 0.30f));
        LoadExternalWavs();
    }

    private static void EnsureSoundsDirectoryReadme()
    {
        try
        {
            Directory.CreateDirectory(SoundsFolderPath);
            string readmePath = Path.Combine(SoundsFolderPath, "README.txt");
            if (!File.Exists(readmePath))
            {
                var sb = new StringBuilder();
                sb.AppendLine("ChaosChess - Поддержка реальных WAV-звуков (PCM 16-bit / IEEE Float, моно или стерео, любой Hz)");
                sb.AppendLine("Положите сюда файлы с нужными именами и перезапустите сервер (или раунд):");
                foreach (var kv in WavFileNames)
                    sb.AppendLine($"- {kv.Value}  ({kv.Key})");
                File.WriteAllText(readmePath, sb.ToString(), Encoding.UTF8);
            }
        }
        catch
        {
        }
    }

    private static void LoadExternalWavs()
    {
        int loaded = 0;
        foreach (var kv in WavFileNames)
        {
            string full = Path.Combine(SoundsFolderPath, kv.Value);
            if (!File.Exists(full))
                continue;

            try
            {
                if (TryLoadWav(full, out float[] left48k, out float[] right48k))
                {
                    if (right48k != null)
                        BakeTrueStereo(kv.Key, left48k, right48k);
                    else
                        Bake(kv.Key, left48k);
                    loaded++;
                }
            }
            catch (Exception ex)
            {
                LabLogger.Warn($"[ChaosChess] Не удалось загрузить WAV '{kv.Value}': {ex.Message}");
            }
        }

        if (loaded > 0)
            LabLogger.Info($"[ChaosChess] Загружено реальных WAV-звуков: {loaded} из {SoundsFolderPath}");
    }

    private static bool TryLoadWav(string path, out float[] outLeft, out float[] outRight)
    {
        outLeft = null;
        outRight = null;
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length < 44) return false;
        if (Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" || Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE")
            return false;

        int pos = 12;
        ushort audioFormat = 1;
        ushort channels = 1;
        int sampleRate = 48000;
        ushort bitsPerSample = 16;
        int dataOffset = -1;
        int dataSize = 0;

        while (pos + 8 <= bytes.Length)
        {
            string chunkId = Encoding.ASCII.GetString(bytes, pos, 4);
            int chunkSize = BitConverter.ToInt32(bytes, pos + 4);
            pos += 8;
            if (pos + chunkSize > bytes.Length) break;

            if (chunkId == "fmt " && chunkSize >= 16)
            {
                audioFormat = BitConverter.ToUInt16(bytes, pos);
                channels = BitConverter.ToUInt16(bytes, pos + 2);
                sampleRate = BitConverter.ToInt32(bytes, pos + 4);
                bitsPerSample = BitConverter.ToUInt16(bytes, pos + 14);
            }
            else if (chunkId == "data")
            {
                dataOffset = pos;
                dataSize = chunkSize;
                break;
            }
            pos += chunkSize + (chunkSize & 1);
        }

        if (dataOffset < 0 || dataSize <= 0 || channels == 0 || sampleRate <= 0)
            return false;

        int bytesPerSample = bitsPerSample / 8;
        if (bytesPerSample <= 0) return false;
        int frameBytes = bytesPerSample * channels;
        int availBytes = Math.Min(dataSize, bytes.Length - dataOffset);
        int srcFrames = Math.Min(availBytes / frameBytes, sampleRate * 7);
        if (srcFrames <= 0) return false;
        var srcL = new float[srcFrames];
        var srcR = channels >= 2 ? new float[srcFrames] : null;

        for (int i = 0; i < srcFrames; i++)
        {
            int p = dataOffset + i * frameBytes;
            srcL[i] = ReadSample(bytes, p, audioFormat, bitsPerSample);
            if (srcR != null)
                srcR[i] = ReadSample(bytes, p + bytesPerSample, audioFormat, bitsPerSample);
        }

        outLeft = ResamplePad48k(srcL, sampleRate);
        if (srcR != null)
            outRight = ResamplePad48k(srcR, sampleRate);
        return outLeft.Length > 0;
    }

    private static float ReadSample(byte[] b, int offset, ushort fmt, ushort bits)
    {
        if (fmt == 3 && bits == 32)
            return Mathf.Clamp(BitConverter.ToSingle(b, offset), -1f, 1f);
        if (bits == 16)
            return BitConverter.ToInt16(b, offset) / 32768f;
        if (bits == 8)
            return (b[offset] - 128) / 128f;
        if (bits == 24)
        {
            int v = b[offset] | (b[offset + 1] << 8) | ((sbyte)b[offset + 2] << 16);
            return v / 8388608f;
        }
        if (bits == 32)
            return BitConverter.ToInt32(b, offset) / 2147483648f;
        return 0f;
    }

    private static float[] ResamplePad48k(float[] src, int srcRate)
    {
        if (src.Length == 0) return new float[480];
        int targetLen = Math.Max(480, (int)Math.Round(src.Length * (double)SampleRate / srcRate));
        int padded = Pad480(targetLen);
        var dst = new float[padded];
        double ratio = (double)srcRate / SampleRate;
        for (int i = 0; i < targetLen; i++)
        {
            double sp = i * ratio;
            int idx0 = (int)sp;
            if (idx0 >= src.Length - 1)
            {
                dst[i] = src[src.Length - 1];
            }
            else
            {
                float frac = (float)(sp - idx0);
                dst[i] = Mathf.Lerp(src[idx0], src[idx0 + 1], frac);
            }
        }
        return dst;
    }

    public static byte AllocateControllerId()
    {
        for (byte id = 110; id < 250; id++)
        {
            if (_usedIds.Add(id))
                return id;
        }
        return 0;
    }

    public static void ReleaseControllerId(byte id)
    {
        if (id >= 110)
            _usedIds.Remove(id);
    }

    // Привязываем оба динамика прямо к игроку (его ушам слева и справа) —
    // тогда поворот камеры не ломает лево/право стерео!
    public static StereoRig SpawnStereo(Player player, float volume, World.ComputerStation monitor = null, HashSet<Player> audience = null)
    {
        EnsureInitialized();
        if (player == null || player.IsDestroyed || player.GameObject == null)
            return null;

        byte leftId = AllocateControllerId();
        byte rightId = AllocateControllerId();

        if (leftId==0 || rightId==0)
        {
            ReleaseControllerId(leftId); ReleaseControllerId(rightId);
            return null;
        }
        Transform parent = player.GameObject.transform;
        Vector3 leftWorld = parent.TransformPoint(new Vector3(-0.65f, 1.55f, 0.20f));
        Vector3 rightWorld = parent.TransformPoint(new Vector3(0.65f, 1.55f, 0.20f));

        bool onlySelf = monitor == null;
        if (!onlySelf)
        {
            parent = null;
            leftWorld = monitor.ScreenCenter - monitor.RightDir * .2f;
            rightWorld = monitor.ScreenCenter + monitor.RightDir * .2f;
        }
        var leftToy = SpeakerToy.Create(leftWorld, Quaternion.identity, Vector3.one, parent, true);
        var rightToy = SpeakerToy.Create(rightWorld, Quaternion.identity, Vector3.one, parent, true);

        SetupSpeaker(leftToy, leftId, volume, player, onlySelf);
        SetupSpeaker(rightToy, rightId, volume, player, onlySelf);

        if (audience!=null)
        {
            if (leftToy!=null) leftToy.ValidPlayers=p=>audience.Contains(p);
            if (rightToy!=null) rightToy.ValidPlayers=p=>audience.Contains(p);
        }
        return new StereoRig
        {
            Left = leftToy,
            Right = rightToy,
            LeftId = leftId,
            RightId = rightId
        };
    }

    private static void SetupSpeaker(SpeakerToy toy, byte controllerId, float volume, Player onlyForPlayer, bool onlySelf)
    {
        if (toy == null)
            return;

        toy.IsStatic = false;
        toy.ControllerId = controllerId;
        toy.IsSpatial = !onlySelf;
        toy.Volume = Mathf.Clamp01(volume);
        toy.MinDistance = 2.0f;
        toy.MaxDistance = 6f;
        if (onlySelf && onlyForPlayer != null)
            toy.ValidPlayers = p => p == onlyForPlayer;
        else
            toy.ValidPlayers = null;
    }

    public static void GetStereoClips(ArcadeSfx sfx, float pan01, out float[] left, out float[] right)
    {
        EnsureInitialized();
        int bucket = pan01 < 0.36f ? 0 : (pan01 > 0.64f ? 2 : 1);
        left = _leftVariants[sfx][bucket];
        right = _rightVariants[sfx][bucket];
    }

    private static void Bake(ArcadeSfx sfx, float[] mono)
    {
        float[] lGains = { 1.0f, 0.82f, 0.30f };
        float[] rGains = { 0.30f, 0.82f, 1.0f };

        var lArr = new float[3][];
        var rArr = new float[3][];
        for (int b = 0; b < 3; b++)
        {
            lArr[b] = Scale(mono, lGains[b]);
            rArr[b] = Scale(mono, rGains[b]);
        }
        _leftVariants[sfx] = lArr;
        _rightVariants[sfx] = rArr;
    }

    private static void BakeTrueStereo(ArcadeSfx sfx, float[] left48k, float[] right48k)
    {
        float[] lGains = { 1.0f, 0.85f, 0.40f };
        float[] rGains = { 0.40f, 0.85f, 1.0f };

        var lArr = new float[3][];
        var rArr = new float[3][];
        for (int b = 0; b < 3; b++)
        {
            lArr[b] = Scale(left48k, lGains[b]);
            rArr[b] = Scale(right48k, rGains[b]);
        }
        _leftVariants[sfx] = lArr;
        _rightVariants[sfx] = rArr;
    }

    private static float[] Scale(float[] src, float gain)
    {
        var dst = new float[src.Length];
        for (int i = 0; i < src.Length; i++)
            dst[i] = src[i] * gain;
        return dst;
    }

    private static int Pad480(int count) => ((count + 479) / 480) * 480;

    private static float[] Chime(params int[] notes)
    {
        int step = SampleRate / 10;
        var samples = new float[(notes.Length+3)*step];
        for (int n=0; n<notes.Length; n++)
            for (int i=0; i<4*step; i++)
            {
                double t = (double)i/SampleRate, phase = 2*Math.PI*notes[n]*t;
                double env = Math.Min(1,t*200)*Math.Exp(-14*t)*(1-t/.4);
                samples[n*step+i] += (float)(.17*env*(Math.Sin(phase)+.18*Math.Sin(phase*2)));
            }
        return samples;
    }

    private static float[] GenDualTone(float dur, float f1, float f2, float amp)
    {
        int n = Pad480((int)(dur * SampleRate));
        var s = new float[n];
        int half = n / 2;
        double phase = 0;
        for (int i = 0; i < n; i++)
        {
            float f = i < half ? f1 : f2;
            phase += f / SampleRate;
            float localT = (i < half ? (float)i / half : (float)(i - half) / (n - half));
            float env = Mathf.Sin(localT * Mathf.PI) * 0.7f + (1f - localT) * 0.3f;
            float wave = (phase - Math.Floor(phase)) < 0.5 ? 1f : -1f;
            s[i] = wave * amp * env;
        }
        return s;
    }

    private static float[] GenWoodKnock(float dur, float freq, float amp)
    {
        int n = Pad480((int)(dur * SampleRate));
        var s = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / n;
            float env = Mathf.Pow(1f - t, 3.2f) * Mathf.Min(1f, i / 40f);
            float val = Mathf.Sin(2f * Mathf.PI * freq * ((float)i / SampleRate))
                      + 0.4f * Mathf.Sin(2f * Mathf.PI * freq * 1.9f * ((float)i / SampleRate));
            s[i] = val * amp * env;
        }
        return s;
    }

}
