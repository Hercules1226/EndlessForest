using UnityEngine;

public enum AttackType { Melee, Projectile, Magic }

// 영웅(전사·궁수·마법사)의 능력치를 담는 데이터 에셋
[CreateAssetMenu(menuName = "EndlessForest/Hero Data", fileName = "HeroData")]
public class HeroData : ScriptableObject
{
    [Header("기본 정보")]
    public string displayName = "영웅";
    [TextArea] public string description;
    public GameObject prefab;
    public Color themeColor = Color.white;

    [Header("능력치")]
    public float maxHp = 100f;
    public float moveSpeed = 5f;

    [Header("대시 (Space)")]
    [Tooltip("한 번 대시할 때 이동하는 거리")] public float dashDistance = 4f;
    [Tooltip("대시에 걸리는 시간(초). 짧을수록 순간이동처럼 빠름")] public float dashDuration = 0.18f;
    [Tooltip("대시 후 다시 쓸 수 있을 때까지 기다리는 시간(초)")] public float dashCooldown = 0.8f;
    [Tooltip("대시하는 동안 피해를 받지 않음")] public bool dashInvincible = true;

    [Header("공격")]
    public AttackType attackType = AttackType.Melee;
    public float damage = 10f;
    [Tooltip("근접: (칼 모델이 없을 때) 공격 거리 / 원거리: 투사체가 날아가는 최대 거리")] public float attackRange = 2f;
    [Tooltip("다음 공격까지 기다리는 시간(초). 버튼을 누르고 있으면 이 간격으로 연속 공격")] public float attackCooldown = 0.8f;
    [Tooltip("(칼 모델이 없을 때) 근접 공격 부채꼴 각도(도)")] public float meleeArc = 150f;
    [Tooltip("맞은 몬스터를 밀어내는 힘")] public float knockbackForce = 5f;

    [Header("공격 애니메이션")]
    [Tooltip("공격 동작 재생 속도 (쿨타임이 짧으면 빠르게)")] public float attackAnimSpeed = 1f;
    [Tooltip("공격 동작 시작 후 실제 공격이 시작되는 시점(초)")] public float attackHitDelay = 0.25f;
    [Tooltip("근접: 칼날 판정이 켜져 있는 시간(초)")] public float attackActiveTime = 0.3f;

    [Header("콤보 (근접 전용, 비워 두면 콤보 없음)")]
    [Tooltip("클릭할 때마다 1타 → 2타 → 3타 순서로 나가는 공격들")] public ComboStep[] combo;
    [Tooltip("한 단계가 끝난 뒤 이 시간 안에 다시 클릭해야 다음 단계로 이어짐(초)")] public float comboWindow = 0.5f;

    [Header("투사체 (궁수·마법사)")]
    public GameObject projectilePrefab;
    public float projectileSpeed = 12f;
    [Tooltip("0보다 크면 클릭한 지점에서 터지며 주변에 범위 피해")] public float aoeRadius = 0f;
    [Tooltip("화살이 꿰뚫고 지나갈 수 있는 적 수 (0 = 첫 번째 적에서 멈춤)")] public int pierceCount = 0;
}

// 콤보 한 단계의 설정값
[System.Serializable]
public class ComboStep
{
    public string name = "베기";
    [Tooltip("기본 데미지에 곱하는 배율")] public float damageMultiplier = 1f;
    [Tooltip("기본 넉백에 곱하는 배율")] public float knockbackMultiplier = 1f;
    [Tooltip("공격 동작 재생 속도")] public float animSpeed = 1f;
    [Tooltip("동작 시작 후 칼날 판정이 켜지는 시점(초)")] public float hitDelay = 0.1f;
    [Tooltip("칼날 판정이 켜져 있는 시간(초)")] public float activeTime = 0.25f;
    [Tooltip("다음 공격 입력을 받기까지 걸리는 시간(초)")] public float recovery = 0.45f;
    [Tooltip("공격하며 앞으로 내딛는 거리")] public float lunge = 0.3f;
    [Tooltip("칼 궤적 색")] public Color trailColor = new Color(0.55f, 0.75f, 1f);
    [Tooltip("0보다 크면 화면이 흔들림 (막타용)")] public float cameraShake = 0f;
}
