using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// WASD로 이동하고, Space로 대시, 마우스 왼쪽 버튼으로 마우스 방향을 향해 공격
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(Health))]
public class PlayerController : MonoBehaviour
{
    public static PlayerController Instance { get; private set; }

    public HeroData Data { get; private set; }
    public Health Health { get; private set; }

    CharacterController controller;
    CharacterAnimator anim;
    Transform model;
    Camera cam;
    MeleeWeapon weapon;
    float attackTimer;
    float faceTargetTimer;

    // 콤보 상태
    int comboIndex;          // 다음에 나갈 콤보 단계 (0 = 1타)
    float comboResetTimer;   // 0이 되면 콤보가 1타로 돌아감
    float attackBuffer;      // 공격 중에 미리 눌러 둔 클릭을 잠깐 기억 (선입력)
    Vector3 faceDir;

    // 대시 상태
    float dashTimer;          // 0보다 크면 대시 중
    float dashCooldownTimer;  // 0이 되어야 다시 대시 가능
    Vector3 dashDir;

    public bool IsDashing => dashTimer > 0f;

    void Awake()
    {
        Instance = this;
        controller = GetComponent<CharacterController>();
        Health = GetComponent<Health>();
        anim = GetComponent<CharacterAnimator>();
        model = transform.Find("Model");
        cam = Camera.main;
        weapon = GetComponentInChildren<MeleeWeapon>();
        Health.OnDeath += () => { if (anim != null) anim.Die(); };
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void Setup(HeroData data)
    {
        Data = data;
        var upgrades = HeartUpgrades.Instance;
        Health.Init(data.maxHp * (upgrades != null ? upgrades.MaxHpMultiplier : 1f)); // 최대 체력 업그레이드 반영
        // 쓰러지기 직전에 황금 하트가 있으면 대신 깨지면서 살려 줌
        Health.DeathSaver = () => HeartUpgrades.Instance != null && HeartUpgrades.Instance.TryRevive(Health);
        // 방어구 업그레이드만큼 받는 피해를 줄임
        Health.DamageModifier = amount => HeartUpgrades.Instance != null ? amount * HeartUpgrades.Instance.ArmorMultiplier : amount;
    }

    bool Animated => anim != null && anim.HasAnimator;

    void Update()
    {
        if (Data == null || GameManager.Instance.State != GameState.Playing)
        {
            if (Animated) anim.SetSpeed(0f);
            if (IsDashing) EndDash();
            return;
        }

        if (dashCooldownTimer > 0f) dashCooldownTimer -= Time.deltaTime;

        // 대시 중에는 정해진 방향으로 미끄러지기만 하고 다른 입력은 받지 않음
        if (IsDashing)
        {
            UpdateDash();
            return;
        }

        Vector3 dir = ReadMoveInput();
        var kb = Keyboard.current;
        if (kb != null && kb.spaceKey.wasPressedThisFrame && dashCooldownTimer <= 0f && !Health.IsDead)
        {
            StartDash(dir.sqrMagnitude > 0.01f ? dir : transform.forward);
            return;
        }

        Move(dir);
        HandleAttackInput();
    }

    Vector3 ReadMoveInput()
    {
        Vector2 input = Vector2.zero;
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) input.y += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) input.y -= 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) input.x -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) input.x += 1f;
        }
        Vector3 dir = new Vector3(input.x, 0f, input.y);
        if (dir.sqrMagnitude > 1f) dir.Normalize();
        return dir;
    }

    // ---------- 대시 ----------
    void StartDash(Vector3 dir)
    {
        dir.y = 0f;
        dashDir = dir.normalized;
        dashTimer = Mathf.Max(Data.dashDuration, 0.01f);
        dashCooldownTimer = dashTimer + Data.dashCooldown;
        faceTargetTimer = 0f;   // 공격 방향 고정 해제
        attackBuffer = 0f;      // 대시 전에 눌러 둔 공격 선입력은 버림
        transform.rotation = Quaternion.LookRotation(dashDir);
        if (Data.dashInvincible) Health.Invulnerable = true;
        AudioManager.Play(Sfx.Dash);
        if (Animated) anim.SetSpeed(1f);
    }

    void UpdateDash()
    {
        float dt = Mathf.Min(Time.deltaTime, dashTimer); // 마지막 프레임에 거리를 넘지 않도록
        float speed = Data.dashDistance / Mathf.Max(Data.dashDuration, 0.01f);
        controller.Move((dashDir * speed + Vector3.down * 5f) * dt);
        dashTimer -= Time.deltaTime;
        if (dashTimer <= 0f || Health.IsDead) EndDash();
    }

    void EndDash()
    {
        dashTimer = 0f;
        Health.Invulnerable = false;
    }

    void Move(Vector3 dir)
    {
        controller.Move((dir * Data.moveSpeed + Vector3.down * 5f) * Time.deltaTime);
        bool moving = dir.sqrMagnitude > 0.01f;

        // 공격 직후 잠깐은 공격 방향을 바라보고, 그 외에는 이동 방향을 바라봄
        faceTargetTimer -= Time.deltaTime;
        Vector3 look = faceTargetTimer > 0f ? faceDir : dir;
        if (look.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look), 15f * Time.deltaTime);

        if (Animated)
        {
            anim.SetSpeed(moving ? 1f : 0f);
        }
        else if (model != null)
        {
            model.localPosition = new Vector3(0f, moving ? Mathf.Abs(Mathf.Sin(Time.time * 12f)) * 0.12f : 0f, 0f);
        }
    }

    // ---------- 공격 입력 ----------
    void HandleAttackInput()
    {
        attackTimer -= Time.deltaTime;

        // 입력이 끊기고 시간이 지나면 콤보 초기화
        if (comboResetTimer > 0f)
        {
            comboResetTimer -= Time.deltaTime;
            if (comboResetTimer <= 0f) comboIndex = 0;
        }

        var mouse = Mouse.current;
        if (mouse == null) return;
        // 선입력: 공격 동작 중에 클릭해도 버리지 않고 0.35초 동안 기억했다가, 동작이 끝나는 순간 다음 콤보로 이어줌
        if (mouse.leftButton.wasPressedThisFrame) attackBuffer = 0.35f;
        attackBuffer -= Time.deltaTime;
        bool wantsAttack = mouse.leftButton.isPressed || attackBuffer > 0f; // 누르고 있어도 연속 공격
        if (!wantsAttack || attackTimer > 0f) return;
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return; // UI 위 클릭은 무시

        Vector3 aimPoint;
        if (!GetMouseGroundPoint(out aimPoint)) return;

        Vector3 dir = aimPoint - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
        dir.Normalize();

        attackBuffer = 0f;
        faceDir = dir;
        faceTargetTimer = 0.4f;
        transform.rotation = Quaternion.LookRotation(dir);

        // 하트로 산 쿨다운 업그레이드 (1 = 그대로, 작을수록 빠름)
        float cd = HeartUpgrades.Instance != null ? HeartUpgrades.Instance.CooldownMultiplier : 1f;

        bool useCombo = Data.attackType == AttackType.Melee && Data.combo != null && Data.combo.Length > 0;
        if (useCombo)
        {
            ComboStep step = Data.combo[comboIndex];
            attackTimer = step.recovery * cd;                         // 이 단계가 끝나야 다음 입력 가능
            comboResetTimer = step.recovery * cd + Data.comboWindow;  // 이 안에 누르면 다음 단계
            StartCoroutine(ComboRoutine(step, comboIndex, dir, cd));
            comboIndex = (comboIndex + 1) % Data.combo.Length;        // 마지막 다음은 다시 1타
        }
        else
        {
            attackTimer = Data.attackCooldown * cd;
            StartCoroutine(AttackRoutine(dir, aimPoint, cd));
        }
    }

    // 마우스 커서가 가리키는 땅 위의 지점 구하기
    bool GetMouseGroundPoint(out Vector3 point)
    {
        point = Vector3.zero;
        if (cam == null) cam = Camera.main;
        if (cam == null) return false;

        Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
        Plane ground = new Plane(Vector3.up, Vector3.zero);
        float enter;
        if (!ground.Raycast(ray, out enter)) return false;
        point = ray.GetPoint(enter);
        return true;
    }

    // 공격 동작을 시작하고, 칼이 닿거나 화살을 놓는 순간에 실제 공격
    // cd = 쿨다운 배율. 쿨다운이 줄면 동작과 판정 시점도 같이 빨라져서 다음 공격과 겹치지 않음
    IEnumerator AttackRoutine(Vector3 dir, Vector3 aimPoint, float cd = 1f)
    {
        if (Animated) anim.Attack(Data.attackAnimSpeed / cd);
        if (Animated && Data.attackHitDelay > 0f) yield return new WaitForSeconds(Data.attackHitDelay * cd);
        if (Health.IsDead) yield break;

        if (Data.attackType == AttackType.Melee)
        {
            AudioManager.Play(Sfx.Swing);
            // 칼 모델이 있으면 실제 칼날 판정, 없으면 예전 부채꼴 판정
            if (weapon != null) weapon.Swing(transform, Data.damage, Data.knockbackForce, Data.attackActiveTime);
            else MeleeSlash(dir);
        }
        else Shoot(dir, aimPoint);
    }

    // 콤보 한 단계: 동작 재생 → 앞으로 내딛기 → 칼날 판정 → (막타면) 화면 흔들림
    IEnumerator ComboRoutine(ComboStep step, int index, Vector3 dir, float cd = 1f)
    {
        if (Animated) anim.ComboAttack(index + 1, step.animSpeed / cd);
        if (step.lunge > 0f) StartCoroutine(Lunge(dir, step.lunge, 0.12f * cd));
        if (step.hitDelay > 0f) yield return new WaitForSeconds(step.hitDelay * cd);
        if (Health.IsDead) yield break;

        float damage = Data.damage * step.damageMultiplier;
        float knockback = Data.knockbackForce * step.knockbackMultiplier;
        AudioManager.Play(Sfx.Swing, step.cameraShake > 0f ? 1.2f : 1f, 0.08f);
        if (weapon != null) weapon.Swing(transform, damage, knockback, step.activeTime, step.trailColor);
        else MeleeSlash(dir);

        if (step.cameraShake > 0f) CameraFollow.Shake(step.cameraShake, step.activeTime + 0.1f);
    }

    // 공격하면서 짧게 앞으로 미끄러지듯 내딛기 (CharacterController로 움직여 벽을 뚫지 않음)
    IEnumerator Lunge(Vector3 dir, float distance, float duration)
    {
        float t = 0f;
        while (t < duration && !Health.IsDead)
        {
            float dt = Time.deltaTime;
            controller.Move(dir * (distance / duration) * dt);
            t += dt;
            yield return null;
        }
    }

    // (칼 모델이 없을 때 쓰는 예비 판정) 바라보는 방향 부채꼴 안의 적을 모두 베기
    void MeleeSlash(Vector3 dir)
    {
        float halfArc = Data.meleeArc * 0.5f;
        var targets = new List<Enemy>();
        foreach (var e in Enemy.All)
        {
            Vector3 to = e.transform.position - transform.position;
            to.y = 0f;
            float d = to.magnitude;
            if (d > Data.attackRange) continue;
            if (d < 0.8f || Vector3.Angle(dir, to) <= halfArc) targets.Add(e);
        }
        foreach (var e in targets) e.TakeHit(Data.damage, e.transform.position - transform.position, Data.knockbackForce);
        HitEffect.Spawn(transform.position + dir * Data.attackRange * 0.5f, Data.attackRange * 0.55f, Data.themeColor);
    }

    // 궁수: 마우스 방향으로 화살 / 마법사: 클릭한 지점까지 날아가 터지는 마법 구슬
    void Shoot(Vector3 dir, Vector3 aimPoint)
    {
        Vector3 spawnPos = transform.position + Vector3.up * 0.9f + dir * 0.6f;
        float distance = Data.attackRange;
        if (Data.aoeRadius > 0f)
        {
            Vector3 flat = aimPoint - transform.position;
            flat.y = 0f;
            distance = Mathf.Clamp(flat.magnitude, 1f, Data.attackRange);
        }
        AudioManager.Play(Data.aoeRadius > 0f ? Sfx.Magic : Sfx.Arrow);
        GameObject go = Instantiate(Data.projectilePrefab, spawnPos, Quaternion.LookRotation(dir));
        go.GetComponent<Projectile>().Launch(dir, distance, Data.damage, Data.projectileSpeed, Data.aoeRadius, Data.knockbackForce, Data.themeColor, Data.pierceCount);
    }
}
