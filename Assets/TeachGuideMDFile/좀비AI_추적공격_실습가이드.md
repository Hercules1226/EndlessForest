# 쫓아오는 좀비 (적 AI) 실습 가이드

> 지난 수업(좀비 공격 판정 · 피격 · 리스폰)에서 완성한 `AnimClassScene`을 이어서 사용합니다.
> 이번 수업이 끝나면 **좀비가 기둥을 피해 플레이어를 쫓아와서 공격하고, 플레이어도 맞으면 HP가 줄고 쓰러졌다가 부활하는** 작은 액션 게임이 완성됩니다.

---

## 0. 수업 한눈에 보기

| 차시 | 주제 | 완성 결과 | 핵심 개념 |
|---|---|---|---|
| 1차시 | 좀비가 쫓아오게 하기 | 기둥을 돌아서 플레이어를 따라오는 좀비 | NavMesh, NavMeshAgent, 블렌드 트리 재사용 |
| 2차시 | 좀비 상태 머신 | 감지 → 추적 → 공격 → 포기, 맞으면 멈춤 | enum, switch, 상태 머신, 거리 계산 |
| 3차시 | 플레이어 체력 | 맞으면 움찔, HP 바, 쓰러짐과 부활 | 무적 시간, 회피 무적, 스크립트끼리 연결, UI |

각 차시는 지난번처럼 **"직접 만들기 → Play로 확인 → 원리 설명"** 순서입니다. 확인 포인트를 통과한 뒤 다음 단계로 넘어가세요.

### 강사 사전 준비

믹사모에서 미리 받아 배포 (모두 **Without Skin**, FBX for Unity, 30fps, Keyframe Reduction none)

| 넣을 폴더 | 캐릭터 | 파일 | In Place |
|---|---|---|---|
| `Zombie/Animation` | Y Bot | `Y Bot@Zombie Walk.fbx` | 체크 |
| `Zombie/Animation` | Y Bot | `Y Bot@Zombie Attack.fbx` | - |
| `Player/Animation` | Ch44 | `Ch44_nonPBR@Hit To Body.fbx` | - |
| `Player/Animation` | Ch44 | `Ch44_nonPBR@Dying.fbx` | - |

- 프로젝트에 **AI Navigation** 패키지가 설치되어 있는지 확인 (Window → Package Manager → Unity Registry → AI Navigation)
- 지난 수업 자습 과제였던 **"좀비 행동 상태 그림"**과 **"MoveTowards로 다가오기"**를 해 온 학생이 있다면 1차시 도입에 활용

### 폴더 구조 (이번 수업에서 추가되는 것 ★)

```
Assets/AnimClass/
├── Player/
│   ├── Animation/   ★ Hit To Body, Dying
│   └── Scripts/     ★ PlayerHealth.cs, PlayerHealthBar.cs (AnimPlayerController.cs 수정)
└── Zombie/
    ├── Animation/   ★ Zombie Walk, Zombie Attack
    ├── Prefabs/     (Zombie.prefab에 NavMeshAgent, ZombieAI 추가)
    └── Scripts/     ★ ZombieAI.cs (ZombieHealth.cs 수정)
```

---

## 공통 · 새 애니메이션 임포트 설정

4개 파일 모두 같은 규칙으로 설정합니다. **이 표를 칠판에 적어 두고 시작하세요.**

**Rig 탭**

| 항목 | 플레이어 애니메이션 | 좀비 애니메이션 |
|---|---|---|
| Animation Type | Humanoid | Humanoid |
| Avatar Definition | Copy From Other Avatar | Copy From Other Avatar |
| Source | `Ch44_nonPBR@IdleAvatar` | `Y Bot@Zombie IdleAvatar` |

**Animation 탭**

| 항목 | 설정 |
|---|---|
| Root Transform Rotation | Bake Into Pose **체크**, Based Upon: **Original**, Offset 0 |
| Root Transform Position (Y) | Bake Into Pose **체크**, Based Upon: **Original** |
| Root Transform Position (XZ) | Bake Into Pose **체크**, Based Upon: **Original** |
| Loop Time | Zombie Walk만 체크, 나머지 해제 |

> ⚠️ **Based Upon을 Original로 바꾸는 것을 꼭 확인하세요.** 기본값(Body Orientation)으로 두면 동작이 엉뚱한 방향을 향합니다. 지난 수업에서 펀치가 옆으로 나갔던 원인이 이것이었습니다.

---

## 1차시 · 좀비가 쫓아오게 하기

### 도입 (10분)

자습 과제로 `MoveTowards`를 써서 좀비를 다가오게 해 본 학생의 화면을 보여 주거나, 강사가 직접 시연합니다.

> "좀비가 플레이어에게 똑바로 걸어오다가 기둥에 막혀 버렸어요. 진짜 좀비라면 어떻게 할까요?"

**→ 기둥을 돌아서 와야 합니다. 이렇게 "갈 수 있는 길을 찾아 주는" 기능이 NavMesh입니다.**

### Step 1. 좀비 걷기를 블렌드 트리로 (15분)

`Zombie_Animator`를 엽니다.

1. Parameters에 **Speed (Float)** 추가
2. 기존 Idle 상태를 지우고, 빈 곳 우클릭 → Create State → From New Blend Tree → 이름을 **Locomotion**으로 변경 (주황색 기본 상태가 되도록 Set as Layer Default State)
3. Locomotion을 더블클릭해 블렌드 트리 설정

| 항목 | 값 |
|---|---|
| Blend Type | 1D |
| Parameter | Speed |
| Automate Thresholds | 해제 |

| Motion | Threshold | 시계 아이콘 칸 (재생 배속) |
|---|---|---|
| Zombie Idle | 0 | 1 |
| Zombie Walk | 0.75 | **2.25** |

4. 기존의 Hit, Die 상태와 전환이 Locomotion으로 돌아오게 다시 연결 (Hit → Locomotion: Exit Time 0.8, Duration 0.2)

> 💡 **설명 포인트 — 왜 2.25배속?**
> Zombie Walk는 원래 1초에 약 0.33m밖에 안 가는 아주 느린 걸음입니다. 게임에서 좀비가 1초에 0.75m를 이동하게 할 건데, 애니메이션이 그대로면 **발은 천천히 걷는데 몸은 미끄러지듯 빨리** 움직입니다. 0.75 ÷ 0.33 ≈ 2.25배로 재생하면 발걸음과 이동 속도가 맞습니다. 플레이어 수업에서 배운 "Threshold = 이동 속도" 규칙과 같은 원리입니다.

> ⚠️ **ZombieHealth 수정**: 상태 이름을 Idle에서 Locomotion으로 바꿨으므로, ZombieHealth의 리스폰 코드도 바꿔야 합니다.
> ```csharp
> const string IdleState = "Idle";          // 이전
> const string LocomotionState = "Locomotion";  // 이후 (Play 하는 곳도 같이 변경)
> ```

### Step 2. 바닥과 기둥을 하나로 묶기 (5분)

1. 빈 오브젝트 **Environment** 생성
2. Ground와 Props를 Environment 안으로 드래그

> 💡 길찾기 영역은 "바닥과 장애물"만으로 만들어야 합니다. 플레이어나 좀비까지 포함되면 그 자리가 구멍으로 뚫려 버립니다. 그래서 환경만 따로 묶습니다.

### Step 3. NavMesh 굽기 (10분)

1. Environment 선택 → Add Component → **NavMesh Surface**
2. Collect Objects: **Current Object Hierarchy** (Environment와 그 자식만 사용)
3. Use Geometry: **Render Meshes**
4. **Bake** 버튼

> ✅ **확인 포인트**: Scene 창에 바닥 위로 **파란 영역**이 깔리고, 기둥 주변만 파란색이 비어 있으면 성공

> 💡 **설명 포인트 — NavMesh**
> 파란 영역 = "걸어갈 수 있는 땅"의 지도입니다. 기둥 주변이 비어 있는 이유는 좀비 몸 두께(반지름)만큼 기둥에서 떨어져야 하기 때문입니다. 기둥을 옮기면 **다시 Bake** 해야 지도가 바뀝니다.

### Step 4. 좀비 프리팹에 NavMeshAgent (10분)

Zombie 프리팹을 더블클릭해 열고 Add Component → **Nav Mesh Agent**

| 항목 | 값 | 의미 |
|---|---|---|
| Speed | 0.75 | 블렌드 트리 Walk Threshold와 같게 |
| Angular Speed | 360 | 1초에 돌 수 있는 각도 |
| Acceleration | 8 | 출발·정지 빠르기 |
| Stopping Distance | 1.2 | 목적지 1.2m 앞에서 멈춤 |
| Radius / Height | 0.35 / 1.8 | Capsule Collider와 같게 |

**Player 오브젝트의 Tag를 `Player`로 설정**합니다. (Inspector 맨 위 Tag 드롭다운)

### Step 5. ZombieAI — 1단계: 무조건 쫓아오기 (15분)

`Zombie/Scripts`에 `ZombieAI.cs`를 만들고 프리팹에 붙입니다.

```csharp
using UnityEngine;
using UnityEngine.AI;   // NavMeshAgent를 쓰기 위해 필요

[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Animator))]
public class ZombieAI : MonoBehaviour
{
    public Transform player;

    NavMeshAgent agent;
    Animator animator;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponent<Animator>();

        // Player 태그가 붙은 오브젝트를 자동으로 찾는다.
        if (player == null) player = GameObject.FindWithTag("Player").transform;
    }

    void Update()
    {
        // 목적지를 플레이어 위치로 → NavMesh가 길을 찾아 준다.
        agent.SetDestination(player.position);

        // 실제 이동 속도를 애니메이터에 전달 → 블렌드 트리가 대기/걷기를 섞어 줌
        animator.SetFloat("Speed", agent.velocity.magnitude);
    }
}
```

배치 위치를 바꿔서 가운데 좀비가 기둥 뒤에 있게 합니다.

| 이름 | Position | Rotation Y |
|---|---|---|
| Zombie_1 | (-4, 0, 9) | 180 |
| Zombie_2 | (0, 0, 14) | 180 |
| Zombie_3 | (4, 0, 9) | 180 |

> ✅ **확인 포인트**
> - [ ] Play 하자마자 좀비 3마리가 걸어온다
> - [ ] 가운데 좀비가 기둥에 막히지 않고 **돌아서** 온다
> - [ ] 걷는 발이 바닥에서 미끄러지지 않는다
> - [ ] 플레이어 앞에서 멈추면 Idle 동작으로 돌아간다

> 🔍 **실험해 보기**: Play 중에 Scene 창에서 좀비를 선택하면 **가려는 경로가 선으로** 보입니다. 기둥을 하나 더 놓고 Bake 한 뒤 좀비가 어떻게 돌아오는지 관찰해 보세요.

### 1차시 정리 (5분)

- NavMesh = 걸을 수 있는 땅의 지도, NavMeshAgent = 지도를 보고 걷는 캐릭터
- `SetDestination` 한 줄로 길찾기, `agent.velocity`로 실제 속도를 애니메이터에 전달
- 다음 시간: 지금은 **무조건 쫓아오고 공격도 안 합니다.** 좀비에게 "생각"을 넣어 봅시다.

---

## 2차시 · 좀비 상태 머신

### 도입 (10분)

자습 과제로 그려 온 상태 그림을 비교합니다. 아래 그림을 함께 완성합니다.

```
          플레이어가 8m 안          플레이어가 1.5m 안
  [대기] ─────────────────▶ [추적] ─────────────────▶ [공격]
    ▲                        │  ▲                       │
    │   플레이어가 15m 밖     │  │      공격 동작 끝      │
    └────────────────────────┘  └───────────────────────┘

  어느 상태에서든: 맞으면 → [피격] → 1초 뒤 → [추적]
                   HP 0   → [사망] → 부활하면 → [대기]
```

> 💡 **설명 포인트**: 지난 시간 Animator에서 만든 상태와 화살표(전환)를 **이번엔 코드로** 만듭니다. Animator는 "어떤 동작을 보여 줄까", 이 코드는 "무엇을 할까"를 정합니다.

### Step 6. 좀비 공격 애니메이션 준비 (15분)

**① 애니메이션 이벤트**

`Y Bot@Zombie Attack.fbx` → Animation 탭 → 미리보기에서 **오른팔을 가장 멀리 휘두른 순간**(약 1.05초, 40% 지점)에 Add Event, Function: `OnAttackHit` → Apply

**② Animator에 Attack 상태 추가**

| 추가할 것 | 설정 |
|---|---|
| 파라미터 | Attack (Trigger) |
| Attack 상태 | Motion: Zombie Attack, Speed: **1.3** |
| Locomotion → Attack | 조건 Attack, Has Exit Time 해제, Duration 0.15 |
| Attack → Locomotion | 조건 없음, Has Exit Time 체크, Exit Time 0.92, Duration 0.15 |

> 💡 공격은 Any State가 아니라 **Locomotion에서만** 시작합니다. 맞는 중(Hit)이나 쓰러진 상태(Die)에서 공격이 튀어나오면 안 되기 때문입니다.

### Step 7. ZombieAI — 2단계: 상태 머신 (30분)

ZombieAI를 아래처럼 다시 작성합니다. 학생들과 **enum → Update의 switch → 상태별 함수 → ChangeState** 순서로 하나씩 만들어 가세요.

```csharp
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Animator))]
public class ZombieAI : MonoBehaviour
{
    // ① 좀비가 가질 수 있는 상태 목록
    public enum State { Idle, Chase, Attack, Hit, Dead }

    [Header("대상")]
    public Transform player;

    [Header("거리 (m)")]
    public float detectRange = 8f;    // 이 안에 들어오면 쫓아가기 시작
    public float loseRange = 15f;     // 이보다 멀어지면 포기
    public float attackRange = 1.5f;  // 이 안이면 공격

    [Header("공격")]
    public int damage = 1;
    public float attackDuration = 2f;     // 공격 동작 길이 2.63초 ÷ 배속 1.3
    public float attackHitRadius = 0.7f;

    [Header("피격")]
    public float hitStunDuration = 1f;

    [Header("디버그 (읽기 전용)")]
    [SerializeField] State state = State.Idle;   // Inspector에서 지금 상태를 볼 수 있게

    NavMeshAgent agent;
    Animator animator;
    Transform rightHand;
    float stateTimer;   // 공격·피격 상태에서 남은 시간

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponent<Animator>();
        animator.applyRootMotion = false;
        rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);

        if (player == null) player = GameObject.FindWithTag("Player").transform;

        ChangeState(State.Idle);
    }

    // ② 지금 상태에 맞는 일만 한다
    void Update()
    {
        switch (state)
        {
            case State.Idle:   UpdateIdle();   break;
            case State.Chase:  UpdateChase();  break;
            case State.Attack: UpdateAttack(); break;
            case State.Hit:    UpdateHit();    break;
            case State.Dead:   break;
        }

        float speed = agent.enabled ? agent.velocity.magnitude : 0f;
        animator.SetFloat("Speed", speed);
    }

    // ③ 상태별 행동 — "언제 다른 상태로 넘어갈까?"만 판단
    void UpdateIdle()
    {
        if (DistanceToPlayer() <= detectRange) ChangeState(State.Chase);
    }

    void UpdateChase()
    {
        if (DistanceToPlayer() > loseRange)    { ChangeState(State.Idle);   return; }
        if (DistanceToPlayer() <= attackRange) { ChangeState(State.Attack); return; }

        agent.SetDestination(player.position);
    }

    void UpdateAttack()
    {
        stateTimer -= Time.deltaTime;
        if (stateTimer <= 0f) ChangeState(State.Chase);
    }

    void UpdateHit()
    {
        stateTimer -= Time.deltaTime;
        if (stateTimer <= 0f) ChangeState(State.Chase);
    }

    // ④ 상태를 바꾸고, 새 상태가 "시작될 때 한 번만" 할 일을 한다
    void ChangeState(State newState)
    {
        state = newState;

        switch (newState)
        {
            case State.Idle:
                StopMoving();
                break;

            case State.Chase:
                agent.isStopped = false;
                break;

            case State.Attack:
                StopMoving();
                FacePlayer();
                animator.SetTrigger("Attack");
                stateTimer = attackDuration;
                break;

            case State.Hit:
                StopMoving();
                animator.ResetTrigger("Attack");   // 공격하려던 걸 취소
                stateTimer = hitStunDuration;
                break;

            case State.Dead:
                StopMoving();
                animator.ResetTrigger("Attack");
                agent.enabled = false;   // 쓰러진 좀비는 길찾기에서 빠진다
                break;
        }
    }

    // ⑤ 공격 애니메이션 이벤트 (1단계: 확인만)
    public void OnAttackHit()
    {
        if (state != State.Attack) return;   // 공격 도중 맞아서 취소됐으면 무시
        Debug.Log(name + " 공격!");
    }

    // ── 도우미 함수 ──
    float DistanceToPlayer() { return Vector3.Distance(transform.position, player.position); }

    void StopMoving()
    {
        if (!agent.enabled) return;
        agent.isStopped = true;
        agent.ResetPath();
    }

    void FacePlayer()
    {
        Vector3 direction = player.position - transform.position;
        direction.y = 0f;
        if (direction != Vector3.zero) transform.rotation = Quaternion.LookRotation(direction);
    }

    // Scene 창에서 좀비를 선택하면 거리를 원으로 보여 준다
    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow; Gizmos.DrawWireSphere(transform.position, detectRange);
        Gizmos.color = Color.red;    Gizmos.DrawWireSphere(transform.position, attackRange);
        Gizmos.color = Color.gray;   Gizmos.DrawWireSphere(transform.position, loseRange);
    }
}
```

> ✅ **확인 포인트**
> - [ ] 처음엔 좀비가 가만히 서 있다 (8m 밖)
> - [ ] 다가가면 쫓아오기 시작한다
> - [ ] 가까이 오면 멈춰서 팔을 휘두르고, 휘두르는 순간 Console에 "공격!"이 찍힌다
> - [ ] 멀리 도망가면 포기하고 그 자리에 선다
> - [ ] Play 중 좀비를 선택하면 Inspector의 **State** 칸이 Idle → Chase → Attack으로 바뀌는 게 보인다

> 💡 **설명 포인트 — Update와 ChangeState를 나눈 이유**
> `animator.SetTrigger("Attack")`을 UpdateAttack 안에 넣으면 **매 프레임** 공격 신호를 보내서 동작이 계속 처음부터 다시 시작됩니다. "상태가 시작될 때 한 번만" 할 일은 ChangeState에, "그 상태인 동안 계속" 할 일은 Update 쪽에 둡니다.

> 🔍 **실험해 보기**: detectRange를 3으로 줄이면? loseRange를 detectRange보다 작게(예: 5) 하면 어떤 문제가 생길까? (감지하자마자 포기 → Idle과 Chase를 매 프레임 왔다 갔다)

### Step 8. 맞으면 멈추게 — ZombieHealth와 연결 (15분)

지금은 좀비를 때려도 계속 걸어옵니다. ZombieAI에 함수 3개를 추가합니다.

```csharp
    // ZombieHealth가 부르는 함수들
    public void OnHit()
    {
        if (state == State.Dead) return;
        ChangeState(State.Hit);
    }

    public void OnDie()
    {
        ChangeState(State.Dead);
    }

    public void OnRespawn()
    {
        agent.enabled = true;
        agent.Warp(transform.position);   // NavMesh 위 새 위치로 순간이동
        ChangeState(State.Idle);
    }
```

ZombieHealth에서는 다음을 바꿉니다.

**① 변수 추가와 Start**

```csharp
using UnityEngine.AI;   // 맨 위에 추가

    NavMeshAgent agent;
    ZombieAI ai;

    // Start() 안에 추가
        agent = GetComponent<NavMeshAgent>();
        ai = GetComponent<ZombieAI>();
```

**② 맞았을 때, 쓰러졌을 때 AI에게 알리기**

```csharp
    // TakeDamage의 else 안, SetTrigger(HitParam) 다음 줄
            if (ai != null) ai.OnHit();

    // Die() 안, SetTrigger(DieParam) 다음 줄
        if (ai != null) ai.OnDie();
```

**③ 리스폰 함수를 따로 분리** (3차시에서 플레이어가 부활할 때도 쓰기 위해)

```csharp
    IEnumerator RespawnAfterDelay()
    {
        yield return new WaitForSeconds(respawnDelay);
        ResetZombie();
    }

    // 처음 자리, 처음 체력으로 되돌린다
    public void ResetZombie()
    {
        if (agent != null) agent.enabled = false;   // 위치를 옮기는 동안 길찾기를 끔
        transform.SetPositionAndRotation(spawnPosition, spawnRotation);

        currentHP = maxHP;
        isDead = false;

        animator.ResetTrigger(HitParam);
        animator.ResetTrigger(DieParam);
        animator.ResetTrigger("Attack");
        animator.Play(LocomotionState, 0, 0f);

        SetCollidersEnabled(true);
        if (healthBar != null) healthBar.gameObject.SetActive(true);
        UpdateHealthBar();

        if (ai != null) ai.OnRespawn();
    }
```

**④ 넉백을 agent.Move로**

```csharp
    IEnumerator Knockback(Vector3 attackerPosition, float distance)
    {
        Vector3 direction = transform.position - attackerPosition;
        direction.y = 0f;
        direction.Normalize();

        float elapsed = 0f;
        float movedSoFar = 0f;

        while (elapsed < knockbackDuration && !isDead)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / knockbackDuration);
            float eased = 1f - (1f - t) * (1f - t);

            float step = distance * eased - movedSoFar;   // 이번 프레임에 더 밀려날 거리
            movedSoFar += step;

            if (agent != null && agent.enabled) agent.Move(direction * step);
            else transform.position += direction * step;

            yield return null;
        }
    }
```

> 💡 **설명 포인트 — 왜 agent.Move?**
> NavMeshAgent가 붙은 오브젝트를 `transform.position`으로 직접 옮기면, Agent는 "내가 원래 있던 자리"를 기억하고 있어서 다음 프레임에 **원래 자리로 되돌려** 버립니다. Agent에게 "이만큼 움직였어"라고 알려 주는 `agent.Move`를 써야 합니다.

> ✅ **확인 포인트**
> - [ ] 쫓아오던 좀비를 때리면 멈춰서 움찔하고, 1초 뒤 다시 쫓아온다
> - [ ] 공격하려고 팔을 들던 좀비를 먼저 때리면 공격이 취소된다 (Console에 "공격!"이 안 찍힘)
> - [ ] 쓰러진 좀비는 5초 뒤 처음 자리에서 일어나 대기 상태가 된다

### 2차시 정리 (5분)

- enum으로 상태 목록, switch로 상태별 행동, ChangeState로 "시작할 때 한 번"
- 스크립트끼리 대화: ZombieHealth(맞았다!) → ZombieAI(멈추자)
- NavMeshAgent가 있으면 위치는 `agent.Move` / `agent.Warp`로

---

## 3차시 · 플레이어 체력

### Step 9. 플레이어 Animator에 Hit, Die 추가 (10분)

**임포트 추가 설정**: `Ch44_nonPBR@Hit To Body.fbx`의 Animation 탭에서 **Start를 0 → 3**으로 (앞쪽 0.1초의 멈춤 구간 제거)

`Ch44_Animator`에 추가합니다.

| 추가할 것 | 설정 |
|---|---|
| 파라미터 | Hit (Trigger), Die (Trigger) |
| Hit 상태 | Motion: Hit To Body, Speed: **1.4** |
| Die 상태 | Motion: Dying, Speed: 1 |
| Any State → Hit | 조건 Hit, Has Exit Time 해제, Duration 0.1, Can Transition To Self **해제** |
| Hit → Locomotion | 조건 없음, Has Exit Time 체크, Exit Time **0.6**, Duration 0.25 |
| Any State → Die | 조건 Die, Has Exit Time 해제, Duration 0.15, Can Transition To Self 해제 |

### Step 10. PlayerHealth — 1단계: 일단 맞게 해 보기 (15분)

`Player/Scripts`에 `PlayerHealth.cs`를 만들고 Player에 붙입니다. **일부러 단순하게** 시작합니다.

```csharp
using UnityEngine;

public class PlayerHealth : MonoBehaviour
{
    public int maxHP = 10;

    int currentHP;
    bool isDead;
    Animator animator;

    public bool IsDead { get { return isDead; } }   // 좀비가 확인할 수 있게

    void Start()
    {
        animator = GetComponent<Animator>();
        currentHP = maxHP;
    }

    public void TakeDamage(int damage, Vector3 attackerPosition)
    {
        if (isDead) return;

        currentHP = Mathf.Max(currentHP - damage, 0);
        Debug.Log("플레이어 HP: " + currentHP);

        if (currentHP <= 0)
        {
            isDead = true;
            animator.SetTrigger("Die");
        }
        else
        {
            animator.SetTrigger("Hit");
        }
    }
}
```

ZombieAI의 `OnAttackHit`를 실제 판정으로 바꿉니다.

```csharp
    public void OnAttackHit()
    {
        if (state != State.Attack) return;

        Vector3 center = rightHand != null ? rightHand.position : transform.position + transform.forward + Vector3.up;
        Collider[] hits = Physics.OverlapSphere(center, attackHitRadius);

        foreach (Collider hit in hits)
        {
            PlayerHealth target = hit.GetComponentInParent<PlayerHealth>();
            if (target != null)
            {
                target.TakeDamage(damage, transform.position);
                return;   // 한 번 휘두르면 한 번만 데미지
            }
        }
    }
```

Play 해서 좀비에게 여러 번 맞아 보고, 학생들에게 질문합니다.

> "맞는 모습이 자연스러운가요? 어색한 점을 3가지 찾아보세요."

**학생들이 찾아야 할 어색함**

| 어색한 점 | 원인 |
|---|---|
| 맞아도 계속 걸어 다닐 수 있다 (몸은 움찔하는데 미끄러지듯 이동) | 맞는 동안 조작을 막지 않음 |
| 등 뒤에서 맞았는데 앞으로 배를 감싸며 숙인다 | "앞에서 배를 맞는" 동작인데 방향을 안 맞춤 |
| 좀비 셋에게 둘러싸이면 계속 움찔만 하다가 쓰러진다 | 맞자마자 또 맞음 (무적 시간 없음) |
| 쓰러진 뒤에도 좀비가 계속 때린다 | 좀비가 플레이어 상태를 확인 안 함 |

### Step 11. 어색함 고치기 ① — 조작 막기, 방향 맞추기, 넉백 (20분)

AnimPlayerController에 **피격** 기능을 추가합니다.

**① 변수 추가** (내부 변수 구역, `dashDirection` 아래)

```csharp
    float hitTimer;           // 맞고 움찔하는 남은 시간 (0보다 크면 조작 불가)
    float hitElapsed;         // 맞은 뒤 지난 시간 (넉백 계산용)
    float hitKnockbackDistance;
    float hitKnockbackDuration;
    Vector3 hitDirection;     // 밀려나는 방향
```

**② Update 맨 앞 (대시 확인보다 먼저)**

```csharp
        // ---- 0. 맞는 중이면: 밀려나기만 하고 끝 ----
        if (IsHit())
        {
            UpdateHit();
            return;
        }
```

**③ 피격 함수들** (클래스 맨 아래)

```csharp
    bool IsHit() { return hitTimer > 0f; }

    // PlayerHealth가 호출한다
    public void OnHit(Vector3 attackerPosition, float knockbackDistance, float knockbackDuration, float stunDuration)
    {
        // 하던 행동 취소
        attackTimer = 0f;
        dashTimer = 0f;
        currentSpeed = 0f;
        animator.SetFloat(SpeedParam, 0f);

        // 밀려날 방향 = 때린 쪽의 반대
        hitDirection = transform.position - attackerPosition;
        hitDirection.y = 0f;
        hitDirection.Normalize();

        // 앞에서 맞는 동작이므로 때린 쪽을 바라보게
        if (hitDirection != Vector3.zero)
            transform.rotation = Quaternion.LookRotation(-hitDirection);

        hitKnockbackDistance = knockbackDistance;
        hitKnockbackDuration = Mathf.Max(knockbackDuration, 0.01f);
        hitTimer = stunDuration;
        hitElapsed = 0f;
    }

    void UpdateHit()
    {
        hitTimer -= Time.deltaTime;

        // 이번 프레임에 얼마나 더 밀려나야 하는지 계산해서 속도로 바꾼다
        float before = EaseOut(hitElapsed / hitKnockbackDuration);
        hitElapsed += Time.deltaTime;
        float after = EaseOut(hitElapsed / hitKnockbackDuration);

        float distanceThisFrame = hitKnockbackDistance * (after - before);
        Move(hitDirection * distanceThisFrame / Time.deltaTime);
    }

    // 처음엔 빠르게, 끝엔 천천히
    float EaseOut(float t)
    {
        t = Mathf.Clamp01(t);
        return 1f - (1f - t) * (1f - t);
    }
```

PlayerHealth의 `else` 부분에서 호출합니다.

```csharp
    [Header("피격")]
    public float stunDuration = 0.5f;        // 맞는 동작이 회복 자세로 넘어가는 시점
    public float knockbackDistance = 0.5f;
    public float knockbackDuration = 0.25f;  // 몸이 숙여지는 구간

    AnimPlayerController controller;   // Start에서 GetComponent

        // TakeDamage의 else 안
            animator.SetTrigger("Hit");
            controller.OnHit(attackerPosition, knockbackDistance, knockbackDuration, stunDuration);
```

> 💡 **설명 포인트 — 왜 0.5초?**
> Hit To Body는 1.2초짜리 동작이지만 앞부분 0.5초 동안 몸을 숙이고, 나머지는 천천히 펴는 회복 동작입니다. 1.2초 내내 조작을 막으면 답답하니 **숙이는 동안만** 막고, Animator의 Exit Time(0.6)도 그 시점에 맞춰 이동 동작으로 섞이게 했습니다. 지난 수업에서 좀비 넉백을 애니메이션 리듬에 맞춘 것과 같은 원리입니다.

### Step 12. 어색함 고치기 ② — 무적 시간, 회피 무적 (10분)

PlayerHealth에 추가합니다.

```csharp
    public float invincibleDuration = 1f;   // 맞은 뒤 다시 안 맞는 시간
    float invincibleTimer;

    void Update()
    {
        if (invincibleTimer > 0f) invincibleTimer -= Time.deltaTime;
    }

    // TakeDamage 맨 앞의 if 다음에 추가
        if (invincibleTimer > 0f) return;     // 방금 맞아서 무적
        if (controller.IsDashing()) return;   // 구르는 중에는 피함

    // else 안, SetTrigger 전에 추가
            invincibleTimer = invincibleDuration;
```

AnimPlayerController의 `IsDashing()` 앞에 **public**을 붙여야 PlayerHealth에서 부를 수 있습니다.

```csharp
    public bool IsDashing() { return dashTimer > 0f; }
```

> 💡 **설명 포인트 — 게임 디자인**
> 무적 시간이 없으면 좀비 셋이 번갈아 때릴 때 빠져나갈 수 없습니다. 대부분의 액션 게임이 맞은 직후 잠깐 무적을 줍니다. **구르기 무적**은 "좀비가 팔을 휘두르는 순간 Space"라는 회피 플레이를 만들어 줍니다. 좀비 공격이 팔을 들고 0.8초 뒤에 맞기 때문에, 보고 피할 시간이 충분합니다.

> ✅ **확인 포인트**
> - [ ] 맞으면 때린 좀비 쪽을 보며 움찔하고, 뒤로 살짝 밀린다
> - [ ] 움찔하는 동안은 움직일 수 없고, 0.5초 뒤 바로 다시 움직일 수 있다
> - [ ] 맞은 직후 1초 동안은 다른 좀비에게 맞아도 HP가 줄지 않는다
> - [ ] 좀비가 팔을 휘두를 때 구르면 HP가 줄지 않는다

### Step 13. 쓰러짐과 부활 (15분)

PlayerHealth를 완성합니다.

```csharp
using System.Collections;   // 맨 위에 추가

    [Header("부활")]
    public float respawnDelay = 3f;

    Vector3 spawnPosition;
    Quaternion spawnRotation;
    CharacterController characterController;

    // Start()에 추가
        characterController = GetComponent<CharacterController>();
        spawnPosition = transform.position;
        spawnRotation = transform.rotation;
```

TakeDamage에서 HP가 0이 되면 `Die(attackerPosition)`을 부르도록 바꿉니다.

```csharp
    void Die(Vector3 attackerPosition)
    {
        isDead = true;

        // 때린 쪽을 보고 뒤로 쓰러지도록
        Vector3 toAttacker = attackerPosition - transform.position;
        toAttacker.y = 0f;
        if (toAttacker != Vector3.zero) transform.rotation = Quaternion.LookRotation(toAttacker);

        controller.enabled = false;   // 조작 끄기
        animator.SetFloat("Speed", 0f);
        animator.SetTrigger("Die");

        StartCoroutine(RespawnAfterDelay());
    }

    IEnumerator RespawnAfterDelay()
    {
        yield return new WaitForSeconds(respawnDelay);

        // CharacterController가 켜져 있으면 위치를 바로 못 옮기므로 잠깐 끈다
        characterController.enabled = false;
        transform.SetPositionAndRotation(spawnPosition, spawnRotation);
        characterController.enabled = true;

        currentHP = maxHP;
        isDead = false;
        invincibleTimer = invincibleDuration;   // 부활 직후 잠깐 무적

        animator.ResetTrigger("Hit");
        animator.ResetTrigger("Die");
        animator.Play("Locomotion", 0, 0f);
        controller.enabled = true;

        // 좀비들도 처음 상태로
        foreach (ZombieHealth zombie in FindObjectsByType<ZombieHealth>(FindObjectsSortMode.None))
        {
            zombie.ResetZombie();
        }
    }
```

ZombieAI가 쓰러진 플레이어를 무시하도록 추가합니다.

```csharp
    PlayerHealth playerHealth;   // 변수 추가

    // Start()의 player를 찾은 다음 줄
        playerHealth = player.GetComponent<PlayerHealth>();

    bool IsPlayerAlive()
    {
        return playerHealth == null || !playerHealth.IsDead;
    }

    // UpdateIdle의 조건:  IsPlayerAlive() && DistanceToPlayer() <= detectRange
    // UpdateChase 첫 줄:  if (!IsPlayerAlive() || DistanceToPlayer() > loseRange)
```

> ⚠️ **주의**: `transform.position`을 바꿀 때 CharacterController가 켜져 있으면 위치가 다시 원래대로 돌아옵니다. 잠깐 끄고 옮긴 뒤 다시 켜는 것이 핵심입니다.

### Step 14. 화면 HP 바 (15분)

**① UI 만들기**

1. Hierarchy 우클릭 → UI → **Canvas**, 이름 `UI`
2. Canvas Scaler: UI Scale Mode **Scale With Screen Size**, Reference Resolution 1920 × 1080, Match 0.5
3. UI 안에 UI → **Image**, 이름 `PlayerHPBar`

| 항목 | 값 |
|---|---|
| Anchor (Shift+Alt 누르고 선택) | 왼쪽 위 (top-left) |
| Pos X / Pos Y | 40 / -40 |
| Width / Height | 420 / 32 |
| Color | 어두운 회색, 투명도 약간 |

4. PlayerHPBar 안에 UI → Image, 이름 `Fill`: Anchor를 **가득 채우기(stretch-stretch)**, Left/Right/Top/Bottom 모두 3, Color 빨강
5. PlayerHPBar 안에 UI → Legacy → **Text**, 이름 `Label`: 가득 채우기, 가운데 정렬, 굵게, 흰색, 크기 20

**② PlayerHealthBar.cs** (PlayerHPBar에 붙이기)

```csharp
using UnityEngine;
using UnityEngine.UI;

public class PlayerHealthBar : MonoBehaviour
{
    public RectTransform fill;   // 빨간 막대
    public Text label;           // HP 숫자

    public void SetHP(int current, int max)
    {
        float ratio = max > 0 ? (float)current / max : 0f;

        // Fill의 오른쪽 끝(anchorMax.x)을 비율만큼 옮겨서 길이를 줄인다
        Vector2 anchorMax = fill.anchorMax;
        anchorMax.x = ratio;
        fill.anchorMax = anchorMax;

        if (label != null) label.text = "HP " + current + " / " + max;
    }
}
```

Fill과 Label을 Inspector에 연결합니다.

**③ PlayerHealth와 연결**

```csharp
    [Header("HP 바")]
    public PlayerHealthBar healthBar;

    void UpdateHealthBar()
    {
        if (healthBar != null) healthBar.SetHP(currentHP, maxHP);
    }
```

`UpdateHealthBar()`를 Start 마지막, HP를 깎은 직후, 부활 직후에 부릅니다. Player의 PlayerHealth → Health Bar 칸에 PlayerHPBar를 드래그합니다.

> 💡 **설명 포인트 — 좀비 HP 바와 비교**
> 좀비 HP 바는 3D 세상 속에 있는 막대(Quad)라서 **크기(localScale)**를 줄였고, 플레이어 HP 바는 화면에 붙은 UI라서 **앵커(anchorMax)**를 옮겼습니다. 같은 "막대 줄이기"를 3D와 UI에서 각각 어떻게 하는지 비교해 보세요.

> ✅ **최종 확인 포인트**
> - [ ] 화면 왼쪽 위에 HP 10 / 10이 보인다
> - [ ] 맞을 때마다 1칸씩 줄어든다
> - [ ] 10대 맞으면 쓰러지고, 좀비들이 공격을 멈춘다
> - [ ] 3초 뒤 처음 자리에서 HP 가득 찬 채로 부활하고, 좀비들도 처음 자리로 돌아간다

### 3차시 정리 (5분)

- 맞는 연출: 조작 막기 + 방향 맞추기 + 넉백, 시간은 **애니메이션 리듬에 맞춘다**
- 무적 시간과 회피 무적 → 게임이 "할 만해진다"
- CharacterController가 있으면 위치를 옮기기 전에 잠깐 끈다
- 3D 막대는 Scale, UI 막대는 Anchor

---

## 자주 생기는 문제

| 증상 | 원인 | 해결 |
|---|---|---|
| 좀비가 안 움직이고 Console에 `"SetDestination" can only be called on an active agent that has been placed on a NavMesh` | NavMesh를 안 구웠거나 좀비가 파란 영역 밖에 있음 | Environment에서 Bake, 좀비 위치 확인 |
| 파란 영역에 플레이어·좀비 모양 구멍이 뚫림 | NavMesh Surface가 씬 전체를 수집함 | Collect Objects를 Current Object Hierarchy로, Environment 안에는 바닥·기둥만 |
| 좀비가 기둥을 뚫고 지나감 | 기둥을 옮기고 다시 안 구움 | Bake 다시 |
| 좀비 발이 미끄러짐 | 블렌드 트리 Walk Threshold·배속과 Agent Speed 불일치 | Threshold = Speed = 0.75, Walk 배속 2.25 |
| `NullReferenceException` (FindWithTag 줄) | Player에 Player 태그가 없음 | Player의 Tag 설정 |
| 좀비가 공격 동작을 계속 처음부터 반복 | SetTrigger를 Update 쪽에서 매 프레임 호출 | ChangeState의 Attack 케이스에서 한 번만 |
| 좀비가 Idle과 Chase를 왔다 갔다 하며 떨림 | loseRange가 detectRange보다 작음 | loseRange > detectRange |
| 맞은 좀비가 밀렸다가 원래 자리로 순간이동 | NavMeshAgent가 있는데 transform.position으로 넉백 | agent.Move 사용 |
| 리스폰한 좀비가 안 움직임 | agent.enabled = true / Warp 누락 | OnRespawn 확인 |
| `OnAttackHit has no receiver` | ZombieAI가 Animator와 다른 오브젝트에 있음 / 이름 오타 | 프리팹 루트에 붙이기, 철자 확인 |
| 플레이어가 부활 위치로 안 돌아감 | CharacterController를 안 끄고 위치 변경 | enabled = false → 이동 → true |
| 부활했는데 조작이 안 됨 | controller.enabled = true 누락 | RespawnAfterDelay 확인 |
| 맞는 동작이 엉뚱한 방향 | Root Transform Rotation의 Based Upon이 Body Orientation | Original로 변경 |
| 부활 후 바로 Hit 동작이 나옴 | 트리거가 남아 있음 | ResetTrigger 후 Play("Locomotion") |

---

## 도전 과제 (빨리 끝난 학생용)

| 난이도 | 과제 | 힌트 |
|---|---|---|
| ★ | 좀비마다 감지 거리·속도를 다르게 (느린 좀비, 빠른 좀비) | 프리팹 인스턴스에서 detectRange, Agent Speed 수정 (배속도 같이!) |
| ★ | 좀비가 플레이어를 발견하면 Console에 "발견!" | ChangeState의 Chase 케이스 |
| ★★ | 플레이어가 맞으면 화면 가장자리가 빨갛게 번쩍 | 화면 전체 Image + 코루틴으로 투명도 조절 |
| ★★ | 쓰러진 좀비 수 / 남은 좀비 수를 화면에 표시 | static 변수 또는 GameManager, UI Text |
| ★★ | 좀비가 플레이어를 놓치면 처음 자리로 돌아가기 | 새 상태 `Return`, SetDestination(spawnPosition) |
| ★★★ | 무적 시간 동안 플레이어가 깜빡이기 | Renderer.enabled를 0.1초마다 껐다 켜기 |
| ★★★ | 빠른 좀비 추가: Zombie Run 애니메이션 + 감지 시 달리기 | 블렌드 트리에 Run 추가, Agent Speed를 상태별로 변경 |

---

## 다음 수업 예고

이제 "쫓아오는 적 + 서로 싸우기 + 체력"이 모두 갖춰졌습니다. 다음에는 **좀비가 끝없이 몰려오게** 만듭니다.

- 정해진 위치에서 좀비가 일정 시간마다 생성 (Instantiate, 스폰 포인트)
- 웨이브: 1웨이브 3마리 → 2웨이브 5마리 → 점점 많아지게
- 점수와 게임 오버 화면

여기까지 하면 탑다운 엔드리스 웨이브 서바이벌 게임의 기본 구조가 완성됩니다.
