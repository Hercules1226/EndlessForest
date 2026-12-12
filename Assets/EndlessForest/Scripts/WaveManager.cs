using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// 웨이브마다 몬스터 수·체력·속도를 늘리고, 다 처치하면 자동으로 다음 웨이브 시작
// 커스텀 레벨(레벨 에디터)이 정해져 있으면 웨이브마다 정해 둔 몬스터를 정해 둔 수만큼 내보냄.
//   마지막 웨이브를 넘기면 마지막 웨이브 구성을 반복하면서 그때부터 체력·속도가 늘어남 (끝없이 진행)
// bossEvery 웨이브마다(기본 10, 20, 30...) 보스가 나오고, 그 웨이브의 일반 몬스터 수는 줄어듦.
//   보스까지 모두 쓰러뜨려야 웨이브 클리어
public class WaveManager : MonoBehaviour
{
    public static WaveManager Instance { get; private set; }

    [Header("몬스터 종류")]
    public List<EnemyData> enemyTypes = new List<EnemyData>();

    [Header("웨이브 난이도")]
    public int baseCount = 6;
    public int countPerWave = 3;
    public float hpGrowthPerWave = 0.15f;
    public float speedGrowthPerWave = 0.03f;
    public float maxSpeedMultiplier = 1.6f;

    [Header("스폰")]
    public float spawnInterval = 0.6f;
    public float spawnRadius = 14f;
    public float arenaHalfSize = 23f;
    [Tooltip("웨이브 사이 쉬는 시간(초)")] public float breakTime = 3f;

    [Header("보스")]
    [Tooltip("비워 두면 Resources/Enemy_Boss 를 불러옴")] public EnemyData bossData;
    [Tooltip("이 웨이브마다 보스 등장 (0 = 보스 없음)")] public int bossEvery = 10;
    [Tooltip("보스 몸 크기 배율")] public float bossScale = 2f;
    [Tooltip("보스가 다시 나올 때마다 늘어나는 체력 (0.5 = 50%)")] public float bossHpGrowthPerAppearance = 0.5f;
    [Tooltip("보스 웨이브의 일반 몬스터 수 배율")] [Range(0f, 1f)] public float bossWaveMinionRatio = 0.5f;
    [Tooltip("웨이브 시작 후 보스가 나오기까지 시간(초)")] public float bossSpawnDelay = 1.5f;

    public int Wave { get; private set; }
    public LevelData CustomLevel { get; private set; }   // null이면 기본(무한) 모드
    public event Action<LevelData> OnLevelChanged;
    public event Action<int> OnWaveStarted;
    public event Action<int, float> OnWaveCleared;
    public event Action<Enemy> OnBossSpawned;

    public bool IsBossWave(int wave) => bossData != null && bossEvery > 0 && wave > 0 && wave % bossEvery == 0;

    int remainingToSpawn;
    float timer;
    bool inBreak;
    bool running;
    readonly List<EnemyData> spawnQueue = new List<EnemyData>();   // 커스텀 레벨: 이번 웨이브에 남은 몬스터
    bool bossPending;
    float bossTimer;

    void Awake()
    {
        Instance = this;
        if (bossData == null) bossData = Resources.Load<EnemyData>("Enemy_Boss");
    }

    public void Begin()
    {
        Wave = 0;
        running = true;
        StartNextWave();
    }

    public void Stop() { running = false; }

    // 다음 판부터 이 레벨로 진행 (null = 기본 모드로 되돌림)
    public void SetCustomLevel(LevelData level)
    {
        CustomLevel = level != null ? level.Clone() : null;
        OnLevelChanged?.Invoke(CustomLevel);
    }

    public EnemyData FindEnemy(string id) => enemyTypes.Find(e => e != null && e.name == id);

    // 커스텀 레벨에서 기본 모드처럼 체력·속도를 늘리기 시작하는 웨이브 수 (설계한 웨이브는 그대로)
    int GrowthWaves => CustomLevel != null ? Mathf.Max(0, Wave - CustomLevel.waves.Count) : Wave - 1;

    void StartNextWave()
    {
        Wave++;
        spawnQueue.Clear();
        if (CustomLevel != null && CustomLevel.waves.Count > 0)
        {
            WaveDef def = CustomLevel.waves[Mathf.Min(Wave, CustomLevel.waves.Count) - 1];
            foreach (var s in def.spawns)
            {
                EnemyData data = FindEnemy(s.enemy);
                if (data == null) { Debug.LogWarning("[WaveManager] 레벨에 있는 몬스터를 찾을 수 없어요: " + s.enemy); continue; }
                for (int i = 0; i < s.count; i++) spawnQueue.Add(data);
            }
            // 종류가 한꺼번에 몰려 나오지 않도록 섞기
            for (int i = spawnQueue.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (spawnQueue[i], spawnQueue[j]) = (spawnQueue[j], spawnQueue[i]);
            }
            remainingToSpawn = spawnQueue.Count;
        }
        else remainingToSpawn = baseCount + countPerWave * (Wave - 1);

        bossPending = IsBossWave(Wave);
        bossTimer = bossSpawnDelay;
        if (bossPending)
        {
            // 보스 웨이브: 일반 몬스터는 줄여서 보스에 집중할 수 있게
            int keep = Mathf.CeilToInt(remainingToSpawn * bossWaveMinionRatio);
            if (spawnQueue.Count > 0) spawnQueue.RemoveRange(keep, spawnQueue.Count - keep);
            remainingToSpawn = keep;
        }
        timer = 0.5f;
        inBreak = false;
        OnWaveStarted?.Invoke(Wave);
    }

    void Update()
    {
        if (!running || GameManager.Instance.State != GameState.Playing) return;

        if (inBreak)
        {
            timer -= Time.deltaTime;
            if (timer <= 0f) StartNextWave();
            return;
        }

        if (bossPending && (bossTimer -= Time.deltaTime) <= 0f)
        {
            bossPending = false;
            SpawnBoss();
        }

        if (remainingToSpawn > 0)
        {
            timer -= Time.deltaTime;
            if (timer <= 0f)
            {
                SpawnOne();
                remainingToSpawn--;
                timer = Mathf.Max(0.2f, spawnInterval - Wave * 0.02f);
            }
        }
        else if (!bossPending && Enemy.All.Count == 0)
        {
            inBreak = true;
            timer = breakTime;
            OnWaveCleared?.Invoke(Wave, breakTime);
        }
    }

    void SpawnOne()
    {
        EnemyData data;
        if (spawnQueue.Count > 0)
        {
            data = spawnQueue[spawnQueue.Count - 1];
            spawnQueue.RemoveAt(spawnQueue.Count - 1);
        }
        else data = PickEnemyType();
        var player = PlayerController.Instance;
        if (player == null) return;
        Spawn(data, AroundPlayer(player.transform.position, spawnRadius));
    }

    // 커스텀 레벨의 난이도 (기본 모드는 '보통')
    int Difficulty => CustomLevel != null ? CustomLevel.difficulty : LevelDifficulty.Normal;
    float HpMultiplier => (1f + hpGrowthPerWave * GrowthWaves) * LevelDifficulty.HpOf(Difficulty);
    float SpeedMultiplier => Mathf.Min(maxSpeedMultiplier, 1f + speedGrowthPerWave * GrowthWaves) * LevelDifficulty.SpeedOf(Difficulty);
    float DamageMultiplier => LevelDifficulty.DamageOf(Difficulty);

    Vector3 AroundPlayer(Vector3 center, float radius)
    {
        Vector2 circle = Random.insideUnitCircle.normalized * radius;
        Vector3 pos = center + new Vector3(circle.x, 0f, circle.y);
        pos.x = Mathf.Clamp(pos.x, -arenaHalfSize, arenaHalfSize);
        pos.z = Mathf.Clamp(pos.z, -arenaHalfSize, arenaHalfSize);
        pos.y = 0f;
        return pos;
    }

    Enemy Spawn(EnemyData data, Vector3 pos, float extraHp = 1f)
    {
        if (data == null || data.prefab == null) return null;
        GameObject go = Instantiate(data.prefab, pos, Quaternion.identity);
        var enemy = go.GetComponent<Enemy>();
        enemy.Setup(data, HpMultiplier * extraHp, SpeedMultiplier, DamageMultiplier);
        return enemy;
    }

    void SpawnBoss()
    {
        var player = PlayerController.Instance;
        if (player == null) return;
        int appearance = Wave / bossEvery;   // 몇 번째 보스인지 (1, 2, 3...)
        Enemy boss = Spawn(bossData, AroundPlayer(player.transform.position, spawnRadius * 0.8f),
                           1f + bossHpGrowthPerAppearance * (appearance - 1));
        if (boss == null) return;
        boss.MakeBoss(bossScale);
        var b = boss.GetComponent<Boss>();
        if (b == null) b = boss.gameObject.AddComponent<Boss>();
        b.ArenaHalfSize = arenaHalfSize;
        b.Setup(boss.ContactDamage);
        HitEffect.Spawn(boss.transform.position, 4f, new Color(0.6f, 0.2f, 0.9f));
        OnBossSpawned?.Invoke(boss);
    }

    // 보스가 분노할 때 부하 몬스터를 불러냄 (이번 웨이브에 나올 수 있는 종류 중에서)
    public void SpawnMinions(int count, Vector3 center)
    {
        if (!running) return;
        for (int i = 0; i < count; i++)
        {
            Enemy e = Spawn(PickEnemyType(), AroundPlayer(center, 2.5f));
            if (e != null) HitEffect.Spawn(e.transform.position, 1f, new Color(0.6f, 0.2f, 0.9f));
        }
    }

    float WeightOf(EnemyData e) => e.spawnWeight + e.weightGrowthPerWave * (Wave - e.firstWave);

    EnemyData PickEnemyType()
    {
        float total = 0f;
        foreach (var e in enemyTypes) if (Wave >= e.firstWave) total += WeightOf(e);
        float roll = Random.value * total;
        foreach (var e in enemyTypes)
        {
            if (Wave < e.firstWave) continue;
            roll -= WeightOf(e);
            if (roll <= 0f) return e;
        }
        return enemyTypes.Count > 0 ? enemyTypes[0] : null;
    }
}
