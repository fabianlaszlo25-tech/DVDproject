using UnityEngine;

/// <summary>
/// Self-contained procedural 44.1 kHz casino sound effect synthesizer (chips, cards, roulette ball/wheel,
/// slot lever/reels, wins, jackpots, and losses) using zero external audio assets.
/// Automatically obeys GlobalAudioSettings via AudioListener.volume.
/// </summary>
public class CasinoSoundEffects : MonoBehaviour
{
    private const int SampleRate = 44100;

    private static CasinoSoundEffects instance;

    private AudioSource sfxSource;
    private AudioClip chipClickClip;
    private AudioClip buttonClickClip;
    private AudioClip cardSlideClip;
    private AudioClip cardFlipClip;
    private AudioClip wheelTickClip;
    private AudioClip ballDropClip;
    private AudioClip leverPullClip;
    private AudioClip reelTickClip;
    private AudioClip[] reelStopClips;
    private AudioClip winChimeClip;
    private AudioClip jackpotFanfareClip;
    private AudioClip coinJingleClip;
    private AudioClip lossThudClip;
    private AudioClip errorTapClip;
    private AudioClip plinkoPegClip;

    private static CasinoSoundEffects EnsureInstance()
    {
        if (!Application.isPlaying) return null;

        if (instance == null)
        {
            instance = FindFirstObjectByType<CasinoSoundEffects>();
            if (instance == null)
            {
                GameObject go = new GameObject("CasinoSoundEffects_Runtime");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<CasinoSoundEffects>();
            }
        }
        return instance;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;

        sfxSource = GetComponent<AudioSource>();
        if (sfxSource == null)
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
        }
        sfxSource.playOnAwake = false;
        sfxSource.loop = false;
        sfxSource.spatialBlend = 0f;
        sfxSource.ignoreListenerVolume = false;
        sfxSource.volume = 1f;

        BuildAllClips();
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }

    public static void PlayChipClick()
    {
        CasinoSoundEffects sfx = EnsureInstance();
        if (sfx != null) sfx.PlayClipWithPitch(sfx.chipClickClip, 0.58f, Random.Range(0.94f, 1.06f));
    }

    public static void PlayButtonClick()
    {
        CasinoSoundEffects sfx = EnsureInstance();
        if (sfx != null) sfx.PlayClipWithPitch(sfx.buttonClickClip, 0.52f, Random.Range(0.96f, 1.04f));
    }

    public static void PlayCardSlide()
    {
        CasinoSoundEffects sfx = EnsureInstance();
        if (sfx != null) sfx.PlayClipWithPitch(sfx.cardSlideClip, 0.45f, Random.Range(0.95f, 1.05f));
    }

    public static void PlayCardFlip()
    {
        CasinoSoundEffects sfx = EnsureInstance();
        if (sfx != null) sfx.PlayClipWithPitch(sfx.cardFlipClip, 0.55f, Random.Range(0.96f, 1.04f));
    }

    public static void PlayWheelTick(float speed01)
    {
        CasinoSoundEffects sfx = EnsureInstance();
        if (sfx == null) return;
        float clamped = Mathf.Clamp01(speed01);
        float vol = Mathf.Lerp(0.24f, 0.48f, clamped);
        float pitch = Mathf.Lerp(0.86f, 1.18f, clamped);
        sfx.PlayClipWithPitch(sfx.wheelTickClip, vol, pitch);
    }

    public static void PlayBallDrop()
    {
        CasinoSoundEffects sfx = EnsureInstance();
        if (sfx != null) sfx.PlayClipWithPitch(sfx.ballDropClip, 0.65f, 1f);
    }

    public static void PlayLeverPull()
    {
        CasinoSoundEffects sfx = EnsureInstance();
        if (sfx != null) sfx.PlayClipWithPitch(sfx.leverPullClip, 0.60f, 1f);
    }

    public static void PlayReelTick()
    {
        CasinoSoundEffects sfx = EnsureInstance();
        if (sfx != null) sfx.PlayClipWithPitch(sfx.reelTickClip, 0.25f, Random.Range(0.95f, 1.05f));
    }

    public static void PlayReelStop(int reelIndex)
    {
        CasinoSoundEffects sfx = EnsureInstance();
        if (sfx == null || sfx.reelStopClips == null || sfx.reelStopClips.Length == 0) return;
        int idx = Mathf.Clamp(reelIndex, 0, sfx.reelStopClips.Length - 1);
        sfx.PlayClipWithPitch(sfx.reelStopClips[idx], 0.64f, 1f);
    }

    public static void PlayWinChime()
    {
        CasinoSoundEffects sfx = EnsureInstance();
        if (sfx != null) sfx.PlayClipWithPitch(sfx.winChimeClip, 0.62f, 1f);
    }

    public static void PlayJackpotFanfare()
    {
        CasinoSoundEffects sfx = EnsureInstance();
        if (sfx != null) sfx.PlayClipWithPitch(sfx.jackpotFanfareClip, 0.72f, 1f);
    }

    public static void PlayCoinJingle()
    {
        CasinoSoundEffects sfx = EnsureInstance();
        if (sfx != null) sfx.PlayClipWithPitch(sfx.coinJingleClip, 0.56f, Random.Range(0.97f, 1.03f));
    }

    public static void PlayLossThud()
    {
        CasinoSoundEffects sfx = EnsureInstance();
        if (sfx != null) sfx.PlayClipWithPitch(sfx.lossThudClip, 0.62f, 1f);
    }

    public static void PlayErrorTap()
    {
        CasinoSoundEffects sfx = EnsureInstance();
        if (sfx != null) sfx.PlayClipWithPitch(sfx.errorTapClip, 0.50f, 1f);
    }

    public static void PlayPlinkoPegHit(int rowIndex, int totalRows)
    {
        CasinoSoundEffects sfx = EnsureInstance();
        if (sfx == null) return;
        float progress = totalRows > 1 ? Mathf.Clamp01(rowIndex / (float)(totalRows - 1)) : 0.5f;
        float pitch = Mathf.Lerp(0.90f, 1.28f, progress) + Random.Range(-0.025f, 0.025f);
        sfx.PlayClipWithPitch(sfx.plinkoPegClip, 0.42f, pitch);
    }

    private void PlayClipWithPitch(AudioClip clip, float volume, float pitch)
    {
        if (sfxSource == null || clip == null) return;
        sfxSource.pitch = pitch;
        sfxSource.PlayOneShot(clip, volume);
    }

    private void BuildAllClips()
    {
        chipClickClip = SynthesizeChipClick();
        buttonClickClip = SynthesizeButtonClick();
        cardSlideClip = SynthesizeCardSlide();
        cardFlipClip = SynthesizeCardFlip();
        wheelTickClip = SynthesizeWheelTick();
        ballDropClip = SynthesizeBallDrop();
        leverPullClip = SynthesizeLeverPull();
        reelTickClip = SynthesizeReelTick();
        reelStopClips = new AudioClip[]
        {
            SynthesizeReelStop(0),
            SynthesizeReelStop(1),
            SynthesizeReelStop(2)
        };
        winChimeClip = SynthesizeWinChime();
        jackpotFanfareClip = SynthesizeJackpotFanfare();
        coinJingleClip = SynthesizeCoinJingle();
        lossThudClip = SynthesizeLossThud();
        errorTapClip = SynthesizeErrorTap();
        plinkoPegClip = SynthesizePlinkoPegHit();
    }

    private static AudioClip CreateMonoClip(string clipName, float[] samples)
    {
        AudioClip clip = AudioClip.Create(clipName, samples.Length, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static float NextWhiteNoise(ref uint seed)
    {
        seed = seed * 1664525u + 1013904223u;
        return ((seed >> 8) / (float)0x00FFFFFF) * 2f - 1f;
    }

    private static AudioClip SynthesizeChipClick()
    {
        float duration = 0.042f;
        int len = Mathf.RoundToInt(SampleRate * duration);
        float[] s = new float[len];
        uint seed = 0x1A2B3C4Du;

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float env = Mathf.Exp(-t * 115f);
            float transient = t < 0.004f ? (1f - t / 0.004f) * NextWhiteNoise(ref seed) * 0.45f : 0f;
            float tone = Mathf.Sin(2f * Mathf.PI * 2650f * t) * 0.55f + Mathf.Sin(2f * Mathf.PI * 4200f * t) * 0.35f;
            s[i] = Mathf.Clamp((tone * env + transient) * 0.65f, -1f, 1f);
        }
        return CreateMonoClip("SFX_ChipClick", s);
    }

    private static AudioClip SynthesizeButtonClick()
    {
        float duration = 0.032f;
        int len = Mathf.RoundToInt(SampleRate * duration);
        float[] s = new float[len];
        uint seed = 0x5E6F7A8Bu;

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float thump = Mathf.Sin(2f * Mathf.PI * 180f * t) * Mathf.Exp(-t * 95f) * 0.65f;
            float snap = Mathf.Sin(2f * Mathf.PI * 1900f * t) * Mathf.Exp(-t * 160f) * 0.45f;
            float click = t < 0.003f ? NextWhiteNoise(ref seed) * 0.25f : 0f;
            s[i] = Mathf.Clamp((thump + snap + click) * 0.70f, -1f, 1f);
        }
        return CreateMonoClip("SFX_ButtonClick", s);
    }

    private static AudioClip SynthesizeCardSlide()
    {
        float duration = 0.115f;
        int len = Mathf.RoundToInt(SampleRate * duration);
        float[] s = new float[len];
        uint seed = 0x77119933u;
        float prev = 0f;

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float norm = t / duration;
            float env = Mathf.Sin(norm * Mathf.PI) * Mathf.Exp(-norm * 1.4f);
            float raw = NextWhiteNoise(ref seed);
            // Simple band-pass flavor via difference + smoothing
            float filtered = (raw - prev) * 0.55f;
            prev = prev * 0.72f + raw * 0.28f;
            s[i] = Mathf.Clamp(filtered * env * 0.68f, -1f, 1f);
        }
        return CreateMonoClip("SFX_CardSlide", s);
    }

    private static AudioClip SynthesizeCardFlip()
    {
        float duration = 0.060f;
        int len = Mathf.RoundToInt(SampleRate * duration);
        float[] s = new float[len];
        uint seed = 0x88332211u;
        float lp = 0f;

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float env = Mathf.Exp(-t * 72f);
            float n = NextWhiteNoise(ref seed);
            lp = lp * 0.60f + n * 0.40f;
            float pop = Mathf.Sin(2f * Mathf.PI * 620f * t) * Mathf.Exp(-t * 95f) * 0.45f;
            s[i] = Mathf.Clamp((lp * 0.50f * env + pop) * 0.70f, -1f, 1f);
        }
        return CreateMonoClip("SFX_CardFlip", s);
    }

    private static AudioClip SynthesizeWheelTick()
    {
        float duration = 0.022f;
        int len = Mathf.RoundToInt(SampleRate * duration);
        float[] s = new float[len];
        uint seed = 0x31415927u;

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float env = Mathf.Exp(-t * 185f);
            float wood = Mathf.Sin(2f * Mathf.PI * 1450f * t) * 0.55f + Mathf.Sin(2f * Mathf.PI * 3100f * t) * 0.40f;
            float tap = t < 0.002f ? NextWhiteNoise(ref seed) * 0.30f : 0f;
            s[i] = Mathf.Clamp((wood * env + tap) * 0.65f, -1f, 1f);
        }
        return CreateMonoClip("SFX_WheelTick", s);
    }

    private static AudioClip SynthesizeBallDrop()
    {
        float duration = 0.075f;
        int len = Mathf.RoundToInt(SampleRate * duration);
        float[] s = new float[len];

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float tap1 = (Mathf.Sin(2f * Mathf.PI * 320f * t) * 0.55f + Mathf.Sin(2f * Mathf.PI * 1100f * t) * 0.35f) * Mathf.Exp(-t * 90f);
            float tap2 = 0f;
            if (t >= 0.028f)
            {
                float t2 = t - 0.028f;
                tap2 = (Mathf.Sin(2f * Mathf.PI * 360f * t2) * 0.42f + Mathf.Sin(2f * Mathf.PI * 1240f * t2) * 0.28f) * Mathf.Exp(-t2 * 115f);
            }
            s[i] = Mathf.Clamp((tap1 + tap2) * 0.65f, -1f, 1f);
        }
        return CreateMonoClip("SFX_BallDrop", s);
    }

    private static AudioClip SynthesizeLeverPull()
    {
        float duration = 0.240f;
        int len = Mathf.RoundToInt(SampleRate * duration);
        float[] s = new float[len];
        float[] clickTimes = { 0.012f, 0.062f, 0.118f, 0.175f };
        float phase = 0f;

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float freq = Mathf.Lerp(220f, 120f, t / duration);
            phase += 2f * Mathf.PI * freq / SampleRate;
            float creak = Mathf.Sin(phase) * Mathf.Sin((t / duration) * Mathf.PI) * 0.25f;

            float ratchet = 0f;
            for (int k = 0; k < clickTimes.Length; k++)
            {
                float dt = t - clickTimes[k];
                if (dt >= 0f && dt < 0.025f)
                {
                    ratchet += Mathf.Sin(2f * Mathf.PI * (1400f + k * 140f) * dt) * Mathf.Exp(-dt * 170f) * 0.45f;
                }
            }

            s[i] = Mathf.Clamp((creak + ratchet) * 0.65f, -1f, 1f);
        }
        return CreateMonoClip("SFX_LeverPull", s);
    }

    private static AudioClip SynthesizeReelTick()
    {
        float duration = 0.016f;
        int len = Mathf.RoundToInt(SampleRate * duration);
        float[] s = new float[len];

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float env = Mathf.Exp(-t * 240f);
            s[i] = Mathf.Clamp(Mathf.Sin(2f * Mathf.PI * 950f * t) * env * 0.55f, -1f, 1f);
        }
        return CreateMonoClip("SFX_ReelTick", s);
    }

    private static AudioClip SynthesizeReelStop(int reelIndex)
    {
        float duration = 0.090f;
        int len = Mathf.RoundToInt(SampleRate * duration);
        float[] s = new float[len];
        float latchFreq = 780f + reelIndex * 130f;

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float thud = Mathf.Sin(2f * Mathf.PI * 110f * t) * Mathf.Exp(-t * 48f) * 0.70f;
            float latch = Mathf.Sin(2f * Mathf.PI * latchFreq * t) * Mathf.Exp(-t * 82f) * 0.40f;
            s[i] = Mathf.Clamp((thud + latch) * 0.68f, -1f, 1f);
        }
        return CreateMonoClip($"SFX_ReelStop_{reelIndex}", s);
    }

    private static AudioClip SynthesizeWinChime()
    {
        float duration = 0.400f;
        int len = Mathf.RoundToInt(SampleRate * duration);
        float[] s = new float[len];
        float[] notes = { 392.00f, 493.88f, 587.33f, 783.99f }; // Warm G4-B4-D5-G5 retro triad
        float step = 0.075f;

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float sample = 0f;
            for (int n = 0; n < notes.Length; n++)
            {
                float nt = t - n * step;
                if (nt >= 0f)
                {
                    float env = (1f - Mathf.Exp(-nt * 180f)) * Mathf.Exp(-nt * 8.5f);
                    float wave = Mathf.Sin(2f * Mathf.PI * notes[n] * nt) * 0.7f +
                                 Mathf.Sin(2f * Mathf.PI * notes[n] * 2f * nt) * 0.18f;
                    sample += wave * env;
                }
            }
            s[i] = Mathf.Clamp(sample * 0.34f, -1f, 1f);
        }
        return CreateMonoClip("SFX_WinChime", s);
    }

    private static AudioClip SynthesizeJackpotFanfare()
    {
        float duration = 0.850f;
        int len = Mathf.RoundToInt(SampleRate * duration);
        float[] s = new float[len];
        uint seed = 0xABCDEF01u;
        float[] bellTimes = { 0f, 0.10f, 0.20f, 0.32f, 0.44f, 0.56f };
        float[] bellFreqs = { 523.25f, 659.25f, 783.99f, 1046.50f, 783.99f, 1046.50f };

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float sample = 0f;
            for (int b = 0; b < bellTimes.Length; b++)
            {
                float bt = t - bellTimes[b];
                if (bt >= 0f)
                {
                    float env = Mathf.Exp(-bt * 6.5f);
                    float f = bellFreqs[b];
                    sample += (Mathf.Sin(2f * Mathf.PI * f * bt) * 0.6f + Mathf.Sin(2f * Mathf.PI * f * 2.4f * bt) * 0.22f) * env;
                }
            }

            if (t > 0.22f)
            {
                float ct = t - 0.22f;
                float coinBurst = Mathf.Sin(2f * Mathf.PI * 3800f * ct) * Mathf.Abs(Mathf.Sin(ct * 42f)) * Mathf.Exp(-ct * 3.5f);
                sample += (coinBurst + NextWhiteNoise(ref seed) * 0.04f * Mathf.Exp(-ct * 4f)) * 0.35f;
            }

            s[i] = Mathf.Clamp(sample * 0.38f, -1f, 1f);
        }
        return CreateMonoClip("SFX_JackpotFanfare", s);
    }

    private static AudioClip SynthesizeCoinJingle()
    {
        float duration = 0.280f;
        int len = Mathf.RoundToInt(SampleRate * duration);
        float[] s = new float[len];
        float[] clinkTimes = { 0f, 0.055f, 0.115f, 0.180f };

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float sample = 0f;
            for (int c = 0; c < clinkTimes.Length; c++)
            {
                float ct = t - clinkTimes[c];
                if (ct >= 0f)
                {
                    float f1 = 3400f + c * 220f;
                    float f2 = 5100f + c * 310f;
                    float env = Mathf.Exp(-ct * 38f);
                    sample += (Mathf.Sin(2f * Mathf.PI * f1 * ct) * 0.55f + Mathf.Sin(2f * Mathf.PI * f2 * ct) * 0.35f) * env;
                }
            }
            s[i] = Mathf.Clamp(sample * 0.42f, -1f, 1f);
        }
        return CreateMonoClip("SFX_CoinJingle", s);
    }

    private static AudioClip SynthesizeLossThud()
    {
        float duration = 0.260f;
        int len = Mathf.RoundToInt(SampleRate * duration);
        float[] s = new float[len];
        float phase = 0f;

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float norm = t / duration;
            float freq = Mathf.Lerp(135f, 88f, norm);
            phase += 2f * Mathf.PI * freq / SampleRate;
            float env = (1f - Mathf.Exp(-t * 95f)) * Mathf.Exp(-t * 10.5f);
            float body = Mathf.Sin(phase) * 0.72f + Mathf.Sin(phase * 1.498f) * 0.22f; // muted minor-fifth droop
            s[i] = Mathf.Clamp(body * env * 0.62f, -1f, 1f);
        }
        return CreateMonoClip("SFX_LossThud", s);
    }

    private static AudioClip SynthesizeErrorTap()
    {
        float duration = 0.050f;
        int len = Mathf.RoundToInt(SampleRate * duration);
        float[] s = new float[len];

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float env = Mathf.Exp(-t * 90f);
            float body = Mathf.Sin(2f * Mathf.PI * 210f * t) * 0.65f + Mathf.Sin(2f * Mathf.PI * 155f * t) * 0.35f;
            s[i] = Mathf.Clamp(body * env * 0.60f, -1f, 1f);
        }
        return CreateMonoClip("SFX_ErrorTap", s);
    }

    private static AudioClip SynthesizePlinkoPegHit()
    {
        float duration = 0.055f;
        int len = Mathf.RoundToInt(SampleRate * duration);
        float[] s = new float[len];

        for (int i = 0; i < len; i++)
        {
            float t = i / (float)SampleRate;
            float env = Mathf.Exp(-t * 95f);
            float f1 = Mathf.Sin(2f * Mathf.PI * 1480f * t) * 0.56f;
            float f2 = Mathf.Sin(2f * Mathf.PI * 2960f * t) * 0.30f;
            float f3 = Mathf.Sin(2f * Mathf.PI * 4440f * t) * 0.14f;
            s[i] = Mathf.Clamp((f1 + f2 + f3) * env * 0.65f, -1f, 1f);
        }
        return CreateMonoClip("SFX_PlinkoPegHit", s);
    }
}
