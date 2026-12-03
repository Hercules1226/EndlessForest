using UnityEngine;

// 몬스터 종류별 능력치와 등장 규칙
[CreateAssetMenu(menuName = "EndlessForest/Enemy Data", fileName = "EnemyData")]
public class EnemyData : ScriptableObject
{
    public string displayName = "몬스터";
    public GameObject prefab;

    [Header("능력치")]
    public float maxHp = 20f;
    public float moveSpeed = 2f;
    public float contactDamage = 10f;
    [Tooltip("넉백 저항 (0 = 그대로 밀림, 1 = 전혀 안 밀림)")] [Range(0f, 1f)] public float knockbackResistance = 0f;
    [Tooltip("넉백으로 밀려난 뒤 움직이지 못하는 시간(초)")] public float hitStunTime = 0.35f;

    [Header("드롭")]
    [Tooltip("쓰러질 때 하트를 떨어뜨릴 확률 (0.1 = 10%)")] [Range(0f, 1f)] public float healDropChance = 0.1f;

    [Header("등장 규칙")]
    [Tooltip("이 웨이브부터 등장합니다")] public int firstWave = 1;
    [Tooltip("기본 등장 비중")] public float spawnWeight = 1f;
    [Tooltip("웨이브가 지날 때마다 늘어나는 등장 비중")] public float weightGrowthPerWave = 0f;
}
