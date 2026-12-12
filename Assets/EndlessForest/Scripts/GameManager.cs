using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using Random = UnityEngine.Random;

public enum GameState { CharacterSelect, Playing, Paused, GameOver }

// 캐릭터 선택 → 게임 시작 → 게임 오버 흐름을 관리
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    public HeroData[] heroes;
    public Transform spawnPoint;
    public UIManager ui;
    [Tooltip("쓰러진 뒤 결과 화면이 뜨기까지 시간(초)")] public float gameOverDelay = 1.5f;

    [Header("아이템")]
    [Tooltip("몬스터가 떨어뜨리는 하트 프리팹 (모아서 회복·업그레이드에 씀)")] public GameObject healPickupPrefab;

    public GameState State { get; private set; } = GameState.CharacterSelect;
    public int Kills { get; private set; }
    public float SurviveTime { get; private set; }
    public bool IsPaused => State == GameState.Paused;
    public event Action<bool> OnPauseChanged;   // true = 멈춤, false = 다시 진행

    HeroData currentHero;
    PlayerController player;

    EasterEggs easterEggs;

    void Awake()
    {
        Instance = this;
        easterEggs = GetComponent<EasterEggs>();
        if (easterEggs == null) easterEggs = gameObject.AddComponent<EasterEggs>();
    }

    void Start()
    {
        WaveManager.Instance.OnWaveStarted += ui.ShowWaveStarted;
        WaveManager.Instance.OnWaveCleared += ui.ShowWaveCleared;
        WaveManager.Instance.OnBossSpawned += ui.ShowBossBar;
        WaveManager.Instance.OnWaveStarted += _ => AudioManager.Play(Sfx.WaveStart, 1f, 0f);
        WaveManager.Instance.OnWaveCleared += (_, __) => AudioManager.Play(Sfx.WaveClear, 1f, 0f);
        WaveManager.Instance.OnBossSpawned += _ => { AudioManager.Music(MusicTrack.Boss); AudioManager.Play(Sfx.BossRoar, 1f, 0f); };
        ui.ShowCharacterSelect(heroes);
    }

    public void SelectHero(int index) { StartGame(heroes[index]); }

    public void Retry()
    {
        if (currentHero != null) StartGame(currentHero);
    }

    public void BackToSelect()
    {
        Cleanup();
        State = GameState.CharacterSelect;
        ui.ShowCharacterSelect(heroes);
    }

    void StartGame(HeroData hero)
    {
        Cleanup();
        currentHero = hero;
        Kills = 0;
        SurviveTime = 0f;
        if (HeartUpgrades.Instance != null) HeartUpgrades.Instance.ResetRun();

        GameObject go = Instantiate(hero.prefab, spawnPoint.position, spawnPoint.rotation);
        player = go.GetComponent<PlayerController>();
        player.Setup(hero);
        player.Health.OnChanged += ui.UpdateHp;
        player.Health.OnDeath += GameOver;
        player.Health.OnDamaged += _ => AudioManager.Play(Sfx.PlayerHurt);

        ui.ShowHud(hero);
        ui.UpdateHp(player.Health.CurrentHp, player.Health.maxHp);
        ui.UpdateKills(0);
        ui.UpdateTime(0f);

        State = GameState.Playing;
        AudioManager.Music(MusicTrack.Battle);
        WaveManager.Instance.Begin();
        easterEggs.OnRunStarted();
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame)) TogglePause();

        if (State != GameState.Playing) return;
        SurviveTime += Time.deltaTime;
        ui.UpdateTime(SurviveTime);
    }

    // ---------- 일시정지 ----------
    // 시간을 멈추고(Time.timeScale = 0) 상태를 Paused로 바꿈.
    // 몬스터·웨이브·플레이어·하트 업그레이드는 모두 State == Playing일 때만 움직이므로 함께 멈춤
    public void TogglePause()
    {
        if (State == GameState.Playing) Pause();
        else if (State == GameState.Paused) Resume();
    }

    public void Pause()
    {
        if (State != GameState.Playing) return;
        State = GameState.Paused;
        Time.timeScale = 0f;
        OnPauseChanged?.Invoke(true);
    }

    public void Resume()
    {
        if (State != GameState.Paused) return;
        State = GameState.Playing;
        Time.timeScale = 1f;
        OnPauseChanged?.Invoke(false);
    }

    public void AddKill()
    {
        Kills++;
        ui.UpdateKills(Kills);
    }

    // 확률(chance)에 당첨되면 그 자리에 하트 생성
    public void TryDropHeal(Vector3 position, float chance)
    {
        if (healPickupPrefab == null || State != GameState.Playing) return;
        if (Random.value >= chance) return;
        Instantiate(healPickupPrefab, new Vector3(position.x, 0f, position.z), Quaternion.identity);
    }

    void GameOver()
    {
        State = GameState.GameOver;
        WaveManager.Instance.Stop();
        AudioManager.Music(MusicTrack.None);
        AudioManager.Play(Sfx.GameOver, 1f, 0f);
        StartCoroutine(ShowGameOverLater());
    }

    // 쓰러지는 동작을 잠깐 보여 준 뒤 결과 화면 표시
    IEnumerator ShowGameOverLater()
    {
        yield return new WaitForSeconds(gameOverDelay);
        int wave = WaveManager.Instance.Wave;
        string cause = player != null ? DeathMessages.Cause(player.Health) : "";
        string quip = player != null ? DeathMessages.Quip(player.Health, wave, Kills, SurviveTime) : "";
        ui.ShowGameOver(wave, Kills, SurviveTime, cause, quip);
        AudioManager.Music(MusicTrack.Menu);
    }

    void Cleanup()
    {
        // 일시정지 메뉴에서 다시 시작/캐릭터 선택을 눌렀을 때 시간을 되돌림
        bool wasPaused = State == GameState.Paused;
        Time.timeScale = 1f;
        if (wasPaused) OnPauseChanged?.Invoke(false);

        StopAllCoroutines();
        WaveManager.Instance.Stop();
        foreach (var e in FindObjectsByType<Enemy>()) Destroy(e.gameObject);
        foreach (var p in FindObjectsByType<Projectile>()) Destroy(p.gameObject);
        foreach (var p in FindObjectsByType<EnemyProjectile>()) Destroy(p.gameObject);
        foreach (var h in FindObjectsByType<HealthPickup>()) Destroy(h.gameObject);
        Enemy.All.Clear();
        if (player != null) Destroy(player.gameObject);
        player = null;
    }
}
