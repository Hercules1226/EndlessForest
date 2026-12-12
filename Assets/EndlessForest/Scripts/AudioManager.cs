using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Random = UnityEngine.Random;

// 효과음 종류
public enum Sfx
{
    Click, Swing, Arrow, Magic, Hit, Crit, EnemyDie, EnemyShoot, PlayerHurt, Dash,
    Pickup, Upgrade, Denied, WaveStart, WaveClear, BossRoar, BossSlam, BossCharge, BossDie, Revive, GameOver,
    Jump, Pad, Orb, Portal, Checkpoint, Fall, Clear
}

// 배경 음악 종류
public enum MusicTrack { None, Menu, Battle, Boss, Secret }

// 효과음과 배경 음악을 맡는 관리자.
// 오디오 파일 없이 게임이 켜질 때 코드로 소리를 합성해서 씀 (파형 + 음 높이 변화 + 노이즈)
// 씬에 따로 놓지 않아도 게임이 시작되면 저절로 만들어짐.
// 사용법: AudioManager.Play(Sfx.Hit);  AudioManager.Music(MusicTrack.Battle);
// [M] 키로 소리 끄기/켜기 (설정은 저장됨)
public class AudioManager : MonoBehaviour
{
    const int Rate = 22050;               // 합성 샘플레이트 (레트로 느낌 + 메모리 절약)
    const string MuteKey = "EF_AudioMuted";
    const float FadeTime = 1.2f;          // 음악이 바뀔 때 겹쳐 넘어가는 시간(초)
    const float MinGap = 0.035f;          // 같은 효과음이 이보다 짧은 간격으로 겹치지 않도록

    public float musicVolume = 0.32f;
    public float sfxVolume = 0.8f;

    static AudioManager instance;
    static bool quitting;

    public bool Muted { get; private set; }

    readonly Dictionary<Sfx, AudioClip> clips = new Dictionary<Sfx, AudioClip>();
    readonly Dictionary<MusicTrack, AudioClip> tracks = new Dictionary<MusicTrack, AudioClip>();
    float[] lastPlayed;
    AudioSource[] sfxPool;
    int nextSfx;

    readonly AudioSource[] musicSources = new AudioSource[2];
    AudioLowPassFilter musicFilter;
    int activeMusic;
    MusicTrack currentTrack = MusicTrack.None;
    bool paused;
    GameManager hookedGm;

    // ---------- 바깥에서 부르는 함수 ----------

    public static void Play(Sfx sfx, float volume = 1f, float pitchJitter = 0.06f)
    {
        var m = Get();
        if (m != null) m.PlaySfx(sfx, volume, pitchJitter);
    }

    public static void Music(MusicTrack track)
    {
        var m = Get();
        if (m != null) m.SwitchMusic(track);
    }

    static AudioManager Get()
    {
        if (instance == null && !quitting) Create();
        return instance;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        quitting = false;
        if (instance == null) Create();
    }

    static void Create()
    {
        var go = new GameObject("AudioManager");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<AudioManager>();
    }

    // ---------- 준비 ----------

    void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        Application.quitting += () => quitting = true;

        sfxPool = new AudioSource[16];
        for (int i = 0; i < sfxPool.Length; i++)
        {
            sfxPool[i] = gameObject.AddComponent<AudioSource>();
            sfxPool[i].playOnAwake = false;
            sfxPool[i].spatialBlend = 0f;
        }

        // 음악용 소리는 자식 오브젝트에 둠 (일시정지 때 먹먹하게 만드는 필터가 음악에만 걸리도록)
        var musicGo = new GameObject("Music");
        musicGo.transform.SetParent(transform, false);
        for (int i = 0; i < 2; i++)
        {
            var s = musicGo.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = true;
            s.volume = 0f;
            s.spatialBlend = 0f;
            s.priority = 0;
            musicSources[i] = s;
        }
        musicFilter = musicGo.AddComponent<AudioLowPassFilter>();
        musicFilter.cutoffFrequency = 22000f;

        Muted = PlayerPrefs.GetInt(MuteKey, 0) == 1;
        AudioListener.volume = Muted ? 0f : 1f;

        lastPlayed = new float[Enum.GetValues(typeof(Sfx)).Length];
        for (int i = 0; i < lastPlayed.Length; i++) lastPlayed[i] = -1f;
        BuildSfx();
    }

    void Start()
    {
        if (FindAnyObjectByType<AudioListener>() == null) gameObject.AddComponent<AudioListener>();
        HookGameManager();
        AddMuteHint();
        StartCoroutine(PrebuildMusic());
    }

    // 처음 바뀔 때 멈칫하지 않도록 남은 곡을 한 프레임에 하나씩 미리 만들어 둠
    IEnumerator PrebuildMusic()
    {
        foreach (MusicTrack t in Enum.GetValues(typeof(MusicTrack)))
        {
            if (t == MusicTrack.None) continue;
            yield return null;
            GetTrack(t);
        }
    }

    void HookGameManager()
    {
        var gm = GameManager.Instance;
        if (gm == null || gm == hookedGm) return;
        hookedGm = gm;
        gm.OnPauseChanged += p => paused = p;
    }

    // 캐릭터 선택 화면의 조작법 글자 끝에 소리 끄기 키 안내를 붙임
    void AddMuteHint()
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.ui == null || gm.ui.selectPanel == null) return;
        Transform t = gm.ui.selectPanel.transform.Find("Controls");
        if (t != null && t.TryGetComponent(out Text controls) && !controls.text.Contains("[M]"))
            controls.text += "   [M] 소리 끄기/켜기";
    }

    void OnDestroy()
    {
        if (instance != this) return;
        foreach (var c in clips.Values) Destroy(c);
        foreach (var c in tracks.Values) Destroy(c);
    }

    // ---------- 매 프레임 ----------

    void Update()
    {
        HookGameManager();

        var kb = Keyboard.current;
        if (kb != null && kb.mKey.wasPressedThisFrame) ToggleMute();

        var mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame && PointerOnButton(mouse)) PlaySfx(Sfx.Click, 1f, 0.03f);

        // 음악 겹쳐 넘기기 (일시정지 중에도 흘러가도록 unscaled 시간 사용)
        float dt = Time.unscaledDeltaTime;
        float target = musicVolume * (paused ? 0.55f : 1f);
        float step = musicVolume / FadeTime * dt;
        for (int i = 0; i < 2; i++)
        {
            var s = musicSources[i];
            float goal = i == activeMusic && currentTrack != MusicTrack.None ? target : 0f;
            s.volume = Mathf.MoveTowards(s.volume, goal, step);
            if (s.volume <= 0f && i != activeMusic && s.isPlaying) s.Stop();
        }
        if (currentTrack == MusicTrack.None && musicSources[activeMusic].volume <= 0f && musicSources[activeMusic].isPlaying)
            musicSources[activeMusic].Stop();

        // 일시정지 중에는 음악이 먹먹하게 들림
        float cutoff = paused ? 900f : 22000f;
        musicFilter.cutoffFrequency = Mathf.Lerp(musicFilter.cutoffFrequency, cutoff, 1f - Mathf.Exp(-8f * dt));
    }

    public void ToggleMute()
    {
        Muted = !Muted;
        AudioListener.volume = Muted ? 0f : 1f;
        PlayerPrefs.SetInt(MuteKey, Muted ? 1 : 0);
        PlayerPrefs.Save();
    }

    static readonly List<RaycastResult> uiHits = new List<RaycastResult>();

    // 마우스가 누를 수 있는 UI 버튼 위에 있는지
    static bool PointerOnButton(Mouse mouse)
    {
        var es = EventSystem.current;
        if (es == null) return false;
        var data = new PointerEventData(es) { position = mouse.position.ReadValue() };
        uiHits.Clear();
        es.RaycastAll(data, uiHits);
        if (uiHits.Count == 0) return false;
        var sel = uiHits[0].gameObject.GetComponentInParent<Selectable>();
        return sel != null && sel.IsInteractable() && (sel is Button || sel is Toggle || sel is Dropdown);
    }

    // ---------- 재생 ----------

    void PlaySfx(Sfx sfx, float volume, float pitchJitter)
    {
        if (!clips.TryGetValue(sfx, out AudioClip clip)) return;
        float now = Time.unscaledTime;
        int id = (int)sfx;
        if (now - lastPlayed[id] < MinGap) return;
        lastPlayed[id] = now;

        // 쉬고 있는 소리 통을 찾고, 다 바쁘면 가장 오래된 것을 다시 씀
        AudioSource src = sfxPool[nextSfx];
        for (int i = 0; i < sfxPool.Length; i++)
        {
            var s = sfxPool[(nextSfx + i) % sfxPool.Length];
            if (!s.isPlaying) { src = s; nextSfx = (nextSfx + i) % sfxPool.Length; break; }
        }
        nextSfx = (nextSfx + 1) % sfxPool.Length;

        src.clip = clip;
        src.volume = sfxVolume * volume;
        src.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
        src.Play();
    }

    void SwitchMusic(MusicTrack track)
    {
        if (track == currentTrack) return;
        currentTrack = track;
        if (track == MusicTrack.None) return;   // Update에서 서서히 줄어듦

        activeMusic = 1 - activeMusic;
        var s = musicSources[activeMusic];
        s.Stop();
        s.clip = GetTrack(track);
        s.volume = 0f;
        s.Play();
    }

    AudioClip GetTrack(MusicTrack t)
    {
        if (tracks.TryGetValue(t, out AudioClip c)) return c;
        float[] buf;
        switch (t)
        {
            case MusicTrack.Menu: buf = SongMenu(); break;
            case MusicTrack.Battle: buf = SongBattle(); break;
            case MusicTrack.Boss: buf = SongBoss(); break;
            default: buf = SongSecret(); break;
        }
        Normalize(buf, 0.9f);
        c = MakeClip("Music_" + t, buf);
        tracks[t] = c;
        return c;
    }

    // =====================================================================
    // 합성 도구
    // =====================================================================

    enum Wave { Sine, Square, Saw, Triangle }

    static float Osc(Wave w, double phase)
    {
        float p = (float)(phase - Math.Floor(phase));
        switch (w)
        {
            case Wave.Square: return p < 0.5f ? 1f : -1f;
            case Wave.Saw: return 2f * p - 1f;
            case Wave.Triangle: return 1f - 4f * Mathf.Abs(p - 0.5f);
            default: return Mathf.Sin(p * 2f * Mathf.PI);
        }
    }

    static float Midi(float note) => 440f * Mathf.Pow(2f, (note - 69f) / 12f);

    static float LpCoef(float cutoff) => 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / Rate);

    static AudioClip MakeClip(string name, float[] buf)
    {
        var clip = AudioClip.Create(name, buf.Length, 1, Rate, false);
        clip.SetData(buf, 0);
        return clip;
    }

    static void Normalize(float[] buf, float peak)
    {
        float max = 0f;
        for (int i = 0; i < buf.Length; i++) max = Mathf.Max(max, Mathf.Abs(buf[i]));
        if (max < 1e-5f) return;
        float k = peak / max;
        for (int i = 0; i < buf.Length; i++) buf[i] *= k;
    }

    // ---------- 효과음용 ----------

    // f0 → f1로 미끄러지는 음 하나. 짧게 올라갔다가 서서히 사라짐
    static void Tone(float[] buf, float start, float dur, Wave w, float f0, float f1, float vol,
                     float attack = 0.004f, float vibRate = 0f, float vibDepth = 0f)
    {
        int s0 = (int)(start * Rate), n = (int)(dur * Rate);
        double phase = 0;
        for (int i = 0; i < n && s0 + i < buf.Length; i++)
        {
            float x = (float)i / n, t = (float)i / Rate;
            float f = f0 * Mathf.Pow(f1 / f0, x);
            if (vibDepth > 0f) f *= 1f + vibDepth * Mathf.Sin(2f * Mathf.PI * vibRate * t);
            phase += f / Rate;
            float env = t < attack ? t / attack : (1f - x) * (1f - x);
            buf[s0 + i] += Osc(w, phase) * vol * env;
        }
    }

    // 걸러진 노이즈 (cut0 → cut1 로 밝기가 바뀜). 휙·쾅 같은 소리에 씀
    static void Noise(float[] buf, float start, float dur, float vol, float cut0, float cut1,
                      float attack = 0.002f, int seed = 1)
    {
        var rng = new System.Random(seed);
        int s0 = (int)(start * Rate), n = (int)(dur * Rate);
        float lp = 0f;
        for (int i = 0; i < n && s0 + i < buf.Length; i++)
        {
            float x = (float)i / n, t = (float)i / Rate;
            float white = (float)rng.NextDouble() * 2f - 1f;
            lp += LpCoef(Mathf.Lerp(cut0, cut1, x)) * (white - lp);
            float env = t < attack ? t / attack : (1f - x) * (1f - x);
            buf[s0 + i] += lp * vol * env;
        }
    }

    static float[] Buf(float seconds) => new float[(int)(seconds * Rate)];

    void Add(Sfx sfx, float[] buf, float peak)
    {
        Normalize(buf, peak);
        clips[sfx] = MakeClip("Sfx_" + sfx, buf);
    }

    // 음 여러 개를 차례로 (아르페지오)
    static void Arp(float[] buf, float start, float gap, float dur, Wave w, float vol, params float[] freqs)
    {
        for (int i = 0; i < freqs.Length; i++)
            Tone(buf, start + gap * i, i == freqs.Length - 1 ? dur * 2f : dur, w, freqs[i], freqs[i], vol);
    }

    void BuildSfx()
    {
        float[] b;

        b = Buf(0.05f); Tone(b, 0, 0.05f, Wave.Square, 1300, 900, 1f); Add(Sfx.Click, b, 0.25f);

        b = Buf(0.22f);
        Noise(b, 0, 0.22f, 1f, 700, 3500, 0.06f, 3);
        Tone(b, 0, 0.18f, Wave.Sine, 320, 140, 0.25f, 0.03f);
        Add(Sfx.Swing, b, 0.45f);

        b = Buf(0.16f);
        Tone(b, 0, 0.14f, Wave.Triangle, 700, 360, 1f);
        Noise(b, 0, 0.04f, 0.6f, 6000, 3000, 0.001f, 4);
        Add(Sfx.Arrow, b, 0.4f);

        b = Buf(0.32f);
        Tone(b, 0, 0.3f, Wave.Sine, 480, 1400, 1f, 0.02f, 18f, 0.04f);
        Tone(b, 0, 0.3f, Wave.Sine, 720, 2100, 0.5f, 0.02f);
        Tone(b, 0, 0.2f, Wave.Square, 240, 700, 0.12f, 0.02f);
        Add(Sfx.Magic, b, 0.38f);

        b = Buf(0.15f);
        Tone(b, 0, 0.14f, Wave.Sine, 190, 50, 1f, 0.002f);
        Noise(b, 0, 0.08f, 1.4f, 3000, 700, 0.001f, 5);
        Add(Sfx.Hit, b, 0.5f);

        b = Buf(0.24f);
        Tone(b, 0, 0.14f, Wave.Sine, 190, 50, 1f, 0.002f);
        Noise(b, 0, 0.08f, 1.4f, 3500, 900, 0.001f, 6);
        Tone(b, 0.01f, 0.22f, Wave.Square, 1700, 1700, 0.25f);
        Tone(b, 0.01f, 0.22f, Wave.Sine, 2550, 2550, 0.35f);
        Add(Sfx.Crit, b, 0.6f);

        b = Buf(0.3f);
        Tone(b, 0, 0.28f, Wave.Square, 620, 90, 0.5f);
        Noise(b, 0, 0.2f, 1.2f, 3000, 400, 0.001f, 7);
        Add(Sfx.EnemyDie, b, 0.45f);

        b = Buf(0.12f);
        Tone(b, 0, 0.1f, Wave.Triangle, 520, 300, 1f);
        Noise(b, 0, 0.03f, 0.5f, 5000, 2000, 0.001f, 8);
        Add(Sfx.EnemyShoot, b, 0.3f);

        b = Buf(0.32f);
        Tone(b, 0, 0.3f, Wave.Saw, 230, 80, 1f);
        Tone(b, 0, 0.3f, Wave.Square, 115, 55, 0.4f);
        Noise(b, 0, 0.1f, 0.8f, 1800, 500, 0.001f, 9);
        Add(Sfx.PlayerHurt, b, 0.6f);

        b = Buf(0.24f);
        Noise(b, 0, 0.24f, 1f, 400, 4500, 0.04f, 10);
        Tone(b, 0, 0.2f, Wave.Sine, 200, 520, 0.25f, 0.03f);
        Add(Sfx.Dash, b, 0.42f);

        b = Buf(0.36f);
        Tone(b, 0, 0.12f, Wave.Sine, 988, 988, 1f);
        Tone(b, 0, 0.12f, Wave.Triangle, 988, 988, 0.4f);
        Tone(b, 0.07f, 0.28f, Wave.Sine, 1319, 1319, 1f);
        Tone(b, 0.07f, 0.28f, Wave.Triangle, 1319, 1319, 0.4f);
        Add(Sfx.Pickup, b, 0.45f);

        b = Buf(0.6f);
        Arp(b, 0, 0.065f, 0.22f, Wave.Square, 0.3f, 523, 659, 784, 1047);
        Arp(b, 0, 0.065f, 0.22f, Wave.Sine, 0.7f, 523, 659, 784, 1047);
        Add(Sfx.Upgrade, b, 0.5f);

        b = Buf(0.26f);
        Tone(b, 0, 0.1f, Wave.Square, 170, 160, 1f);
        Tone(b, 0.12f, 0.12f, Wave.Square, 150, 140, 1f);
        Add(Sfx.Denied, b, 0.28f);

        b = Buf(0.9f);
        foreach (float f in new[] { 220f, 330f }) Tone(b, 0, 0.18f, Wave.Saw, f, f, 0.5f, 0.01f);
        foreach (float f in new[] { 220f, 277f, 330f, 440f }) Tone(b, 0.2f, 0.65f, Wave.Saw, f, f, 0.5f, 0.03f, 5f, 0.006f);
        Tone(b, 0.2f, 0.65f, Wave.Sine, 110, 110, 0.8f, 0.03f);
        Add(Sfx.WaveStart, b, 0.5f);

        b = Buf(0.9f);
        Arp(b, 0, 0.08f, 0.25f, Wave.Triangle, 1f, 523, 659, 784, 1047, 1319);
        Arp(b, 0, 0.08f, 0.25f, Wave.Sine, 0.6f, 1047, 1319, 1568, 2093, 2637);
        Add(Sfx.WaveClear, b, 0.5f);

        b = Buf(1.4f);
        Tone(b, 0, 1.35f, Wave.Saw, 95, 50, 1f, 0.15f, 7f, 0.05f);
        Tone(b, 0, 1.35f, Wave.Square, 48, 30, 0.5f, 0.15f, 5f, 0.04f);
        Noise(b, 0, 1.2f, 1.2f, 900, 250, 0.12f, 11);
        Add(Sfx.BossRoar, b, 0.75f);

        b = Buf(0.85f);
        Tone(b, 0, 0.8f, Wave.Sine, 95, 28, 1f, 0.002f);
        Noise(b, 0, 0.6f, 1.6f, 1500, 150, 0.001f, 12);
        Add(Sfx.BossSlam, b, 0.85f);

        b = Buf(0.5f);
        Tone(b, 0, 0.48f, Wave.Saw, 80, 260, 1f, 0.05f);
        Noise(b, 0, 0.48f, 0.9f, 700, 3000, 0.05f, 13);
        Add(Sfx.BossCharge, b, 0.5f);

        b = Buf(1.6f);
        Tone(b, 0, 1.2f, Wave.Sine, 110, 25, 1f, 0.002f);
        Noise(b, 0, 1.0f, 1.5f, 2500, 120, 0.001f, 14);
        Arp(b, 0.35f, 0.09f, 0.3f, Wave.Triangle, 0.35f, 523, 659, 784, 1047, 1319, 1568);
        Add(Sfx.BossDie, b, 0.85f);

        b = Buf(1.3f);
        Arp(b, 0, 0.06f, 0.4f, Wave.Sine, 1f, 523, 784, 1047, 1568, 2093);
        Arp(b, 0.03f, 0.06f, 0.4f, Wave.Triangle, 0.4f, 659, 988, 1319, 1976, 2637);
        Noise(b, 0, 1.0f, 0.3f, 6000, 9000, 0.2f, 15);
        Add(Sfx.Revive, b, 0.6f);

        b = Buf(1.8f);
        float[] down = { 392, 370, 349 };
        for (int i = 0; i < down.Length; i++)
        {
            Tone(b, i * 0.28f, 0.26f, Wave.Triangle, down[i], down[i], 1f, 0.01f);
            Tone(b, i * 0.28f, 0.26f, Wave.Square, down[i], down[i], 0.15f, 0.01f);
        }
        Tone(b, 0.84f, 0.95f, Wave.Triangle, 330, 320, 1f, 0.01f, 6f, 0.012f);
        Tone(b, 0.84f, 0.95f, Wave.Square, 165, 160, 0.15f, 0.01f, 6f, 0.012f);
        Add(Sfx.GameOver, b, 0.5f);

        b = Buf(0.12f); Tone(b, 0, 0.11f, Wave.Square, 280, 580, 1f); Add(Sfx.Jump, b, 0.22f);

        b = Buf(0.32f);
        Tone(b, 0, 0.3f, Wave.Sine, 250, 1100, 1f);
        Tone(b, 0, 0.22f, Wave.Square, 125, 550, 0.2f);
        Add(Sfx.Pad, b, 0.38f);

        b = Buf(0.24f);
        Tone(b, 0, 0.22f, Wave.Sine, 800, 1600, 1f);
        Tone(b, 0, 0.22f, Wave.Triangle, 1200, 2400, 0.5f);
        Add(Sfx.Orb, b, 0.34f);

        b = Buf(0.45f);
        Tone(b, 0, 0.42f, Wave.Saw, 200, 800, 0.5f, 0.02f, 14f, 0.06f);
        Tone(b, 0, 0.42f, Wave.Sine, 400, 1600, 1f, 0.02f, 14f, 0.06f);
        Add(Sfx.Portal, b, 0.4f);

        b = Buf(0.5f);
        Tone(b, 0, 0.14f, Wave.Triangle, 784, 784, 1f);
        Tone(b, 0.1f, 0.38f, Wave.Triangle, 1175, 1175, 1f);
        Tone(b, 0.1f, 0.38f, Wave.Sine, 2350, 2350, 0.3f);
        Add(Sfx.Checkpoint, b, 0.45f);

        b = Buf(0.4f);
        Tone(b, 0, 0.38f, Wave.Square, 620, 140, 1f);
        Noise(b, 0, 0.12f, 0.8f, 3000, 800, 0.001f, 16);
        Add(Sfx.Fall, b, 0.33f);

        b = Buf(1.5f);
        Tone(b, 0, 0.12f, Wave.Square, 523, 523, 0.5f);
        Tone(b, 0.13f, 0.12f, Wave.Square, 523, 523, 0.5f);
        Tone(b, 0.26f, 0.12f, Wave.Square, 523, 523, 0.5f);
        foreach (float f in new[] { 523f, 659f, 784f, 1047f })
        {
            Tone(b, 0.4f, 1.0f, Wave.Square, f, f, 0.25f, 0.01f, 6f, 0.006f);
            Tone(b, 0.4f, 1.0f, Wave.Triangle, f, f, 0.5f, 0.01f);
        }
        Add(Sfx.Clear, b, 0.55f);
    }

    // =====================================================================
    // 배경 음악 (작은 시퀀서). 박자 단위로 음을 찍어 넣고, 끝을 넘친 꼬리는 앞으로 감아서 이음새 없이 반복됨
    // =====================================================================

    struct Inst
    {
        public Wave wave;
        public float attack, decay, sustain, release, cutoff, detune, vibrato;
    }

    static readonly Inst PadInst = new Inst { wave = Wave.Saw, attack = 0.6f, decay = 0.5f, sustain = 0.7f, release = 0.8f, cutoff = 1100f, detune = 0.006f };
    static readonly Inst PluckInst = new Inst { wave = Wave.Triangle, attack = 0.004f, decay = 7f, sustain = 0f, release = 0.15f };
    static readonly Inst SquarePluck = new Inst { wave = Wave.Square, attack = 0.003f, decay = 10f, sustain = 0f, release = 0.05f, cutoff = 2600f };
    static readonly Inst BassInst = new Inst { wave = Wave.Square, attack = 0.004f, decay = 5f, sustain = 0.35f, release = 0.05f, cutoff = 650f };
    static readonly Inst SoftBass = new Inst { wave = Wave.Triangle, attack = 0.01f, decay = 2f, sustain = 0.5f, release = 0.2f };
    static readonly Inst SawBass = new Inst { wave = Wave.Saw, attack = 0.003f, decay = 9f, sustain = 0.25f, release = 0.04f, cutoff = 900f };
    static readonly Inst LeadInst = new Inst { wave = Wave.Square, attack = 0.01f, decay = 3f, sustain = 0.55f, release = 0.08f, cutoff = 3200f, vibrato = 0.006f };
    static readonly Inst FluteInst = new Inst { wave = Wave.Triangle, attack = 0.03f, decay = 2f, sustain = 0.6f, release = 0.2f, vibrato = 0.008f };
    static readonly Inst StabInst = new Inst { wave = Wave.Saw, attack = 0.003f, decay = 12f, sustain = 0f, release = 0.04f, cutoff = 1800f, detune = 0.008f };

    class Song
    {
        public float[] buf;
        public float beat;   // 한 박의 길이(초)
        public Song(float bpm, int bars)
        {
            beat = 60f / bpm;
            buf = new float[Mathf.RoundToInt(bars * 4 * beat * Rate)];
        }

        public void Note(float startBeat, float lenBeats, float midi, Inst inst, float vol)
        {
            int len = buf.Length;
            int s0 = Mathf.RoundToInt(startBeat * beat * Rate);
            float gate = lenBeats * beat;
            int n = (int)((gate + inst.release) * Rate);
            float f = Midi(midi);
            float lpA = inst.cutoff > 0f ? LpCoef(inst.cutoff) : 1f;
            double p1 = 0, p2 = 0.37;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float env = t < inst.attack ? t / inst.attack
                    : inst.sustain + (1f - inst.sustain) * Mathf.Exp(-(t - inst.attack) * inst.decay);
                if (t > gate) env *= Mathf.Max(0f, 1f - (t - gate) / Mathf.Max(inst.release, 0.001f));
                float ff = f;
                if (inst.vibrato > 0f && t > 0.15f) ff *= 1f + inst.vibrato * Mathf.Sin(2f * Mathf.PI * 5.5f * t);
                p1 += ff / Rate;
                float s = Osc(inst.wave, p1);
                if (inst.detune > 0f)
                {
                    p2 += ff * (1f + inst.detune) / Rate;
                    s = (s + Osc(inst.wave, p2)) * 0.5f;
                }
                lp += lpA * (s - lp);
                buf[(s0 + i) % len] += lp * env * vol;
            }
        }

        public void Chord(float startBeat, float lenBeats, int[] notes, Inst inst, float vol)
        {
            foreach (int m in notes) Note(startBeat, lenBeats, m, inst, vol);
        }

        public void Kick(float atBeat, float vol)
        {
            int len = buf.Length, s0 = Mathf.RoundToInt(atBeat * beat * Rate), n = (int)(0.22f * Rate);
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                float x = (float)i / n;
                phase += (45f + 110f * Mathf.Exp(-x * 14f)) / Rate;
                buf[(s0 + i) % len] += Mathf.Sin((float)(phase * 2 * Math.PI)) * (1f - x) * (1f - x) * vol;
            }
        }

        public void Snare(float atBeat, float vol, int seed)
        {
            var rng = new System.Random(seed);
            int len = buf.Length, s0 = Mathf.RoundToInt(atBeat * beat * Rate), n = (int)(0.16f * Rate);
            float lp = 0f, a = LpCoef(5000f);
            for (int i = 0; i < n; i++)
            {
                float x = (float)i / n;
                lp += a * (((float)rng.NextDouble() * 2f - 1f) - lp);
                float body = Mathf.Sin(2f * Mathf.PI * 190f * i / Rate) * Mathf.Exp(-x * 10f) * 0.6f;
                buf[(s0 + i) % len] += (lp + body) * (1f - x) * (1f - x) * vol;
            }
        }

        public void Hat(float atBeat, float vol, int seed)
        {
            var rng = new System.Random(seed);
            int len = buf.Length, s0 = Mathf.RoundToInt(atBeat * beat * Rate), n = (int)(0.045f * Rate);
            float lp = 0f, a = LpCoef(6000f);
            for (int i = 0; i < n; i++)
            {
                float x = (float)i / n;
                float w = (float)rng.NextDouble() * 2f - 1f;
                lp += a * (w - lp);
                buf[(s0 + i) % len] += (w - lp) * (1f - x) * (1f - x) * vol;   // 낮은 소리를 빼서 찰랑거리는 소리만
            }
        }

        // 간단한 멜로디 자동 생성: 음계 위를 조금씩 걸어 다니고, 센박에서는 화음 음에 붙음 (seed가 같으면 늘 같은 멜로디)
        public void Melody(int seed, int bars, int[] chordRoots, bool[] chordMinor, int[] scale, int keyRoot,
                           int lo, int hi, float density, Inst inst, float vol, float startBar = 0f)
        {
            var rng = new System.Random(seed);
            var notes = new List<int>();
            for (int m = lo; m <= hi; m++)
                if (Array.IndexOf(scale, ((m - keyRoot) % 12 + 12) % 12) >= 0) notes.Add(m);
            int idx = notes.Count / 2;

            for (int bar = 0; bar < bars; bar++)
            {
                int ci = bar % chordRoots.Length;
                int root = chordRoots[ci] % 12;
                int third = (root + (chordMinor[ci] ? 3 : 4)) % 12, fifth = (root + 7) % 12;
                float beatPos = 0f;
                while (beatPos < 4f)
                {
                    bool strong = beatPos == 0f || beatPos == 2f;
                    float len = rng.NextDouble() < 0.6 ? 0.5f : (rng.NextDouble() < 0.7 ? 1f : 1.5f);
                    if (beatPos + len > 4f) len = 4f - beatPos;
                    if (strong || rng.NextDouble() < density)
                    {
                        idx = Mathf.Clamp(idx + rng.Next(-2, 3), 0, notes.Count - 1);
                        if (strong)
                        {
                            // 가장 가까운 화음 음으로 맞춤
                            for (int d = 0; d < notes.Count; d++)
                            {
                                int up = Mathf.Min(idx + d, notes.Count - 1), dn = Mathf.Max(idx - d, 0);
                                int pc(int k) => ((notes[k] % 12) + 12) % 12;
                                if (pc(up) == root || pc(up) == third || pc(up) == fifth) { idx = up; break; }
                                if (pc(dn) == root || pc(dn) == third || pc(dn) == fifth) { idx = dn; break; }
                            }
                        }
                        Note((startBar + bar) * 4f + beatPos, len * 0.9f, notes[idx], inst, vol);
                    }
                    beatPos += len;
                }
            }
        }
    }

    static int[] Triad(int root, bool minor) => new[] { root, root + (minor ? 3 : 4), root + 7 };

    static readonly int[] MinorPenta = { 0, 3, 5, 7, 10 };
    static readonly int[] MajorPenta = { 0, 2, 4, 7, 9 };
    static readonly int[] NaturalMinor = { 0, 2, 3, 5, 7, 8, 10 };

    // 캐릭터 선택 화면: 느긋한 숲 분위기 (Am - F - C - G)
    static float[] SongMenu()
    {
        int[] roots = { 45, 41, 48, 43 };            // A2 F2 C3 G2
        bool[] minor = { true, false, false, false };
        var s = new Song(84f, 8);
        for (int c = 0; c < 4; c++)
        {
            float bar = c * 2 * 4f;
            int r = roots[c];
            s.Chord(bar, 8f, Triad(r + 12, minor[c]), PadInst, 0.10f);
            s.Note(bar, 3.5f, r, SoftBass, 0.35f);
            s.Note(bar + 4f, 3.5f, r, SoftBass, 0.3f);
            int[] arp = { r + 24, r + 24 + (minor[c] ? 3 : 4), r + 31, r + 36 };
            int[] order = { 0, 1, 2, 3, 2, 1, 2, 1 };
            for (int i = 0; i < 16; i++) s.Note(bar + i * 0.5f, 0.45f, arp[order[i % 8]], PluckInst, 0.09f);
            for (int i = 0; i < 8; i++) s.Hat(bar + i + 0.5f, 0.05f, 100 + c * 8 + i);
        }
        s.Melody(7, 8, new[] { 45, 45, 41, 41, 48, 48, 43, 43 }, new[] { true, true, false, false, false, false, false, false },
                 MinorPenta, 45, 69, 84, 0.25f, FluteInst, 0.08f);
        return s.buf;
    }

    // 전투: 빠르고 힘찬 곡 (Am Am F G | Am Am Dm E)
    static float[] SongBattle()
    {
        int[] roots = { 45, 45, 41, 43, 45, 45, 38, 40 };
        bool[] minor = { true, true, false, false, true, true, true, false };
        var s = new Song(128f, 8);
        for (int bar = 0; bar < 8; bar++)
        {
            float b0 = bar * 4f;
            int r = roots[bar];
            int[] tri = Triad(r + 24, minor[bar]);
            for (int i = 0; i < 8; i++) s.Note(b0 + i * 0.5f, 0.4f, r + (i % 2 == 1 ? 12 : 0), BassInst, 0.28f);
            int[] order = { 0, 1, 2, 1 };
            for (int i = 0; i < 16; i++) s.Note(b0 + i * 0.25f, 0.2f, tri[order[i % 4]] + (i >= 8 ? 12 : 0), SquarePluck, 0.05f);
            s.Kick(b0, 0.8f); s.Kick(b0 + 2f, 0.8f); s.Kick(b0 + 2.5f, 0.55f);
            s.Snare(b0 + 1f, 0.35f, 200 + bar); s.Snare(b0 + 3f, 0.35f, 300 + bar);
            for (int i = 0; i < 8; i++) s.Hat(b0 + i * 0.5f, i % 2 == 1 ? 0.12f : 0.07f, 400 + bar * 8 + i);
        }
        s.Melody(21, 8, roots, minor, NaturalMinor, 45, 69, 86, 0.65f, LeadInst, 0.07f);
        return s.buf;
    }

    // 보스: 어둡고 몰아붙이는 곡 (Dm Dm Bb A | Dm Dm Gm A)
    static float[] SongBoss()
    {
        int[] roots = { 38, 38, 46, 45, 38, 38, 43, 45 };
        bool[] minor = { true, true, false, false, true, true, true, false };
        var s = new Song(150f, 8);
        for (int bar = 0; bar < 8; bar++)
        {
            float b0 = bar * 4f;
            int r = roots[bar] > 42 ? roots[bar] - 12 : roots[bar];
            for (int i = 0; i < 16; i++) s.Note(b0 + i * 0.25f, 0.2f, r + (i % 4 == 3 ? 12 : 0), SawBass, 0.26f);
            int[] tri = Triad(roots[bar] + 12, minor[bar]);
            for (int i = 0; i < 4; i++) s.Chord(b0 + i + 0.5f, 0.3f, tri, StabInst, 0.06f);
            for (int i = 0; i < 4; i++) s.Kick(b0 + i, 0.85f);
            s.Kick(b0 + 3.5f, 0.5f);
            s.Snare(b0 + 1f, 0.4f, 500 + bar); s.Snare(b0 + 3f, 0.4f, 600 + bar);
            if (bar % 4 == 3) { s.Snare(b0 + 3.5f, 0.3f, 650 + bar); s.Snare(b0 + 3.75f, 0.3f, 660 + bar); }
            for (int i = 0; i < 16; i++) s.Hat(b0 + i * 0.25f, i % 2 == 1 ? 0.09f : 0.05f, 700 + bar * 16 + i);
        }
        int[] harmonicMinor = { 0, 2, 3, 5, 7, 8, 11 };
        s.Melody(33, 8, roots, minor, harmonicMinor, 38, 62, 81, 0.5f, LeadInst, 0.065f);
        return s.buf;
    }

    // 비밀 모드: 신나는 칩튠 (C G Am F)
    static float[] SongSecret()
    {
        int[] roots = { 48, 43, 45, 41, 48, 43, 45, 41 };
        bool[] minor = { false, false, true, false, false, false, true, false };
        var s = new Song(140f, 8);
        for (int bar = 0; bar < 8; bar++)
        {
            float b0 = bar * 4f;
            int r = roots[bar] - 12;
            for (int i = 0; i < 8; i++) s.Note(b0 + i * 0.5f, 0.35f, r + (i % 2 == 1 ? 12 : 0), BassInst, 0.26f);
            int[] tri = Triad(roots[bar] + 24, minor[bar]);
            for (int i = 0; i < 16; i++) s.Note(b0 + i * 0.25f, 0.18f, tri[i % 3] + (i % 6 >= 3 ? 12 : 0), PluckInst, 0.06f);
            s.Kick(b0, 0.75f); s.Kick(b0 + 1.5f, 0.5f); s.Kick(b0 + 2f, 0.75f);
            s.Snare(b0 + 1f, 0.32f, 800 + bar); s.Snare(b0 + 3f, 0.32f, 900 + bar);
            for (int i = 0; i < 8; i++) s.Hat(b0 + i * 0.5f + 0.25f, 0.08f, 1000 + bar * 8 + i);
        }
        s.Melody(42, 8, roots, minor, MajorPenta, 48, 72, 88, 0.7f, LeadInst, 0.07f);
        return s.buf;
    }
}
