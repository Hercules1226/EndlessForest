using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

// 비밀 큐브 러너. 캐릭터 선택 화면 아래쪽 조작법 글자를 7번 누르면 EasterEggs가 Enter()로 연다 (씬 수정 불필요)
// 큐브가 저절로 오른쪽으로 달리고, 점프만으로 가시·블록·구덩이를 피해 결승선까지 가는 리듬 러너
// 게임 상태는 CharacterSelect 그대로라 몬스터·웨이브는 움직이지 않음
//   Space/W/↑/마우스 왼쪽 점프 (누르고 있으면 착지하자마자 다시 점프), R 처음부터, Esc 나가기
//   노란 점프대: 밟으면 높이 튀어 오름 / 분홍 링: 공중에서 닿은 채로 누르면 한 번 더 점프
//   초록 포털: 배로 변신 (누르고 있으면 위로, 떼면 아래로) / 파란 포털: 다시 큐브로
public class SecretDash : MonoBehaviour
{
    static readonly Vector3 Origin = new Vector3(0f, 600f, 0f);           // 숲·비밀 코스와 겹치지 않게 훨씬 위
    static readonly Vector3 CamOffset = new Vector3(0f, 1.5f, -14f);
    const float Speed = 10.4f, Gravity = 85f, JumpSpeed = 21f, PadSpeed = 30f, OrbSpeed = 22f;
    const float ShipLift = 42f, ShipGravity = 38f, ShipMaxVy = 11f;      // 배: 누르면 위로 가속, 떼면 아래로 가속
    const float ShipCamY = 5f;          // 배 구간(바닥 0 ~ 천장 10)에서는 카메라를 통로 가운데에 고정
    const float Half = 0.5f;            // 큐브 반 크기 (큐브 한 변 = 1)
    const float Hurt = 0.4f;            // 가시·링 판정용으로 살짝 줄인 반 크기
    const float LandTolerance = 0.3f;   // 이만큼 아래까지는 블록 윗면으로 올라탄 것으로 봄 (그보다 깊으면 옆면에 부딪힌 것)
    const float FallLimit = -8f, JumpBufferTime = 0.12f, DeathPause = 0.8f;
    const float FinishX = 322f;
    const string BestKey = "SecretDashBest";

    enum Kind { Pad, Orb, ShipPortal, CubePortal }
    class Trigger { public Bounds area; public Transform tr; public bool used; public Kind kind; }
    class Shard { public Transform tr; public Vector3 vel; public float life; }

    GameManager gm;
    GameObject root, hud;
    Text topText, centerText;
    Image progressFill;
    float centerTimer;

    readonly List<Bounds> solids = new List<Bounds>();
    readonly List<Bounds> spikes = new List<Bounds>();
    readonly List<Trigger> triggers = new List<Trigger>();
    readonly List<Shard> shards = new List<Shard>();
    readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
    Mesh spikeMesh;
    Renderer background;

    // 플레이어 (위치 = 큐브 중심)
    Transform cube, body, ship, camAnchor;   // cube = 위치·회전 기준, body = 큐브 모양, ship = 배 모양
    Vector2 pos;
    float vy, jumpBuffer, spin, camY, exhaustTimer;
    bool grounded, dead, cleared, shipMode;
    float deathTimer, readyTimer, runTime;
    int attempts;

    // 들어오기 전 카메라 상태 (나갈 때 되돌림)
    Vector3 savedCamPos, savedOffset;
    Quaternion savedCamRot;

    public bool IsActive => root != null;

    void Awake() { gm = GetComponent<GameManager>(); }

    // ---------- 들어가기 / 나가기 ----------
    public void Enter()
    {
        if (IsActive || gm == null || gm.State != GameState.CharacterSelect) return;

        gm.ui.selectPanel.SetActive(false);
        root = new GameObject("SecretDash");
        BuildLevel();
        BuildPlayer();
        BuildHud();

        var follow = CameraFollow.Instance;
        if (follow != null)
        {
            savedCamPos = follow.transform.position;
            savedCamRot = follow.transform.rotation;
            savedOffset = follow.offset;
            follow.offset = CamOffset;
            follow.overrideTarget = camAnchor;
        }

        attempts = 0;
        Restart();
        AudioManager.Music(MusicTrack.Secret);
        readyTimer = 1.2f;   // 들어오자마자 클릭이 점프로 먹히지 않도록 잠깐 대기
        ShowCenter("<color=#FF7AD9>비밀 큐브 러너!</color>\n<size=34>점프만으로 결승선까지 가 보세요</size>", 2f);
    }

    public void Exit()
    {
        if (!IsActive) return;
        var follow = CameraFollow.Instance;
        if (follow != null)
        {
            follow.overrideTarget = null;
            follow.offset = savedOffset;
            follow.SnapTo(savedCamPos, savedCamRot);
        }

        Destroy(root);
        Destroy(hud);
        foreach (var m in materials.Values) Destroy(m);
        if (spikeMesh != null) Destroy(spikeMesh);
        materials.Clear();
        solids.Clear();
        spikes.Clear();
        triggers.Clear();
        shards.Clear();
        root = hud = null;
        cube = body = ship = camAnchor = null;
        spikeMesh = null;

        gm.ui.ShowCharacterSelect(gm.heroes);
    }

    void Restart()
    {
        attempts++;
        pos = new Vector2(0f, Half);
        vy = spin = jumpBuffer = runTime = 0f;
        grounded = true;
        dead = cleared = false;
        SetShip(false);
        cube.gameObject.SetActive(true);
        foreach (var t in triggers) { t.used = false; t.tr.gameObject.SetActive(true); }
        foreach (var s in shards) Destroy(s.tr.gameObject);
        shards.Clear();
        centerText.gameObject.SetActive(false);
        ApplyPlayerTransform();

        camY = 1.5f;
        UpdateCamAnchor(0f, true);
        var follow = CameraFollow.Instance;
        if (follow != null) follow.SnapTo(camAnchor.position + CamOffset, Quaternion.LookRotation(-CamOffset));
    }

    // ---------- 매 프레임 ----------
    void Update()
    {
        if (!IsActive) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) { Exit(); return; }
        if (kb != null && kb.rKey.wasPressedThisFrame) { attempts = 0; Restart(); return; }

        bool jumpPressed = false, jumpHeld = false;
        if (kb != null)
        {
            jumpPressed = kb.spaceKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame;
            jumpHeld = kb.spaceKey.isPressed || kb.wKey.isPressed || kb.upArrowKey.isPressed;
        }
        if (mouse != null)
        {
            jumpPressed |= mouse.leftButton.wasPressedThisFrame;
            jumpHeld |= mouse.leftButton.isPressed;
        }

        UpdateEffects(dt);
        UpdateHud(dt);

        if (readyTimer > 0f) { readyTimer -= dt; return; }
        if (dead)
        {
            if ((deathTimer -= dt) <= 0f) Restart();
            return;
        }
        if (cleared) return;

        runTime += dt;
        jumpBuffer = jumpPressed ? JumpBufferTime : jumpBuffer - dt;

        // 빠르게 움직여도 벽을 뚫지 않도록 잘게 나눠서 계산
        const int steps = 4;
        float h = dt / steps;
        for (int i = 0; i < steps && !dead && !cleared; i++) Step(h, jumpHeld);

        if (!dead) ApplyPlayerTransform();
        UpdateCamAnchor(dt, false);

        // 배 꽁무니 불꽃 (누르고 있으면 더 많이)
        if (shipMode && !dead && !cleared && (exhaustTimer -= dt) <= 0f)
        {
            exhaustTimer = jumpHeld ? 0.03f : 0.08f;
            Exhaust();
        }
    }

    void Step(float h, bool jumpHeld)
    {
        if (shipMode)
        {
            // 배: 누르고 있으면 위로, 떼면 아래로 (속도 제한이 있어서 살살 조종 가능)
            vy = Mathf.Clamp(vy + (jumpHeld ? ShipLift : -ShipGravity) * h, -ShipMaxVy, ShipMaxVy);
        }
        else if (grounded && (jumpHeld || jumpBuffer > 0f))
        {
            // 바닥에 있고 점프를 누르고 있으면 점프 (누른 채로 있으면 착지하자마자 또 뜀)
            vy = JumpSpeed;
            grounded = false;
            jumpBuffer = 0f;
            AudioManager.Play(Sfx.Jump);
        }

        float prevBottom = pos.y - Half, prevTop = pos.y + Half;
        pos.x += Speed * h;
        if (!shipMode) vy = Mathf.Max(vy - Gravity * h, -40f);
        pos.y += vy * h;
        grounded = false;

        // 블록: 위에서 내려오면 올라타고, 옆에서 부딪히면 실패
        // 아래에서 부딪히면 큐브는 실패, 배는 천장에 닿은 채로 미끄러짐
        Bounds me = new Bounds(pos, new Vector3(Half * 2f * 0.9f, Half * 2f, 1f));
        foreach (var s in solids)
        {
            if (!s.Intersects(me)) continue;
            if (vy <= 0f && prevBottom >= s.max.y - LandTolerance)
            {
                pos.y = s.max.y + Half;
                vy = 0f;
                grounded = true;
                me.center = pos;
            }
            else if (shipMode && vy >= 0f && prevTop <= s.min.y + LandTolerance)
            {
                pos.y = s.min.y - Half;
                vy = 0f;
                me.center = pos;
            }
            else { Die(); return; }
        }

        Bounds hurt = new Bounds(pos, Vector3.one * Hurt * 2f);
        foreach (var s in spikes)
            if (s.Intersects(hurt)) { Die(); return; }

        foreach (var t in triggers)
        {
            if (t.used || !t.area.Intersects(hurt)) continue;
            switch (t.kind)
            {
                case Kind.Pad:
                    if (shipMode) break;
                    vy = PadSpeed;      // 점프대는 닿기만 하면 튀어 오름
                    grounded = false;
                    t.used = true;
                    AudioManager.Play(Sfx.Pad);
                    Burst(t.tr.position, new Color(1f, 0.85f, 0.2f), 8, 4f);
                    break;
                case Kind.Orb:
                    if (shipMode || jumpBuffer <= 0f) break;
                    vy = OrbSpeed;      // 링은 닿은 채로 눌러야 함
                    grounded = false;
                    jumpBuffer = 0f;
                    t.used = true;
                    t.tr.gameObject.SetActive(false);
                    AudioManager.Play(Sfx.Orb);
                    Burst(t.tr.position, new Color(1f, 0.45f, 0.85f), 10, 5f);
                    break;
                case Kind.ShipPortal:
                case Kind.CubePortal:
                    bool toShip = t.kind == Kind.ShipPortal;
                    t.used = true;
                    if (toShip == shipMode) break;
                    SetShip(toShip);
                    AudioManager.Play(Sfx.Portal, 1f, 0f);
                    vy = toShip ? Mathf.Clamp(vy, -ShipMaxVy, ShipMaxVy) : Mathf.Min(vy, 0f);
                    spin = 0f;
                    Burst(W(pos.x, pos.y), toShip ? new Color(0.4f, 1f, 0.5f) : new Color(0.3f, 0.9f, 1f), 14, 6f);
                    CameraFollow.Shake(0.15f, 0.2f);
                    break;
            }
        }

        if (pos.y < FallLimit) { Die(); return; }
        if (pos.x >= FinishX) Clear();
    }

    void ApplyPlayerTransform()
    {
        // 공중에서는 빙글빙글, 바닥에 닿으면 가장 가까운 90도 각도로 맞춤
        // 배는 오르내리는 방향으로 기울어짐
        if (shipMode) spin = Mathf.LerpAngle(spin, Mathf.Clamp(Mathf.Atan2(vy, Speed) * Mathf.Rad2Deg, -40f, 40f), 0.3f);
        else if (grounded) spin = Mathf.LerpAngle(spin, Mathf.Round(spin / 90f) * 90f, 0.5f);
        else spin -= 400f * Time.deltaTime;
        cube.position = W(pos.x, pos.y);
        cube.rotation = Quaternion.Euler(0f, 0f, spin);
    }

    void UpdateCamAnchor(float dt, bool snap)
    {
        // 앞쪽이 더 보이게 살짝 앞을 비추고, 높이는 천천히 따라감
        float target = shipMode ? ShipCamY : Mathf.Max(1.5f, pos.y);
        camY = snap ? target : Mathf.Lerp(camY, target, 3f * dt);
        camAnchor.position = W(pos.x + 5f, camY);
    }

    void Die()
    {
        dead = true;
        deathTimer = DeathPause;
        cube.gameObject.SetActive(false);
        AudioManager.Play(Sfx.Fall);
        Burst(W(pos.x, pos.y), new Color(0.3f, 0.9f, 1f), 24, 8f);
        CameraFollow.Shake(0.4f, 0.3f);

        int percent = Progress();
        int best = PlayerPrefs.GetInt(BestKey, 0);
        if (percent > best) { PlayerPrefs.SetInt(BestKey, percent); PlayerPrefs.Save(); }
        string[] lines = { "앗!", "가시는 아파요", "한 번만 더!", "리듬을 타세요", "거의 다 왔는데..." };
        string line = percent >= 80 ? lines[4] : lines[Random.Range(0, 4)];
        ShowCenter(line + "\n<size=34>" + percent + "%" + (percent > best ? "  <color=#7FD67F>최고 기록!</color>" : "") + "</size>", DeathPause);
    }

    void Clear()
    {
        cleared = true;
        AudioManager.Play(Sfx.Clear, 1f, 0f);
        PlayerPrefs.SetInt(BestKey, 100);
        PlayerPrefs.Save();
        ShowCenter("<color=#FFD640>클리어!</color>\n<size=36>시도 " + attempts + "번   기록 " + runTime.ToString("0.00") + "초</size>" +
                   "\n<size=26>[R] 다시 도전   [Esc] 돌아가기</size>", float.MaxValue);
        CameraFollow.Shake(0.25f, 0.4f);
        for (int i = 0; i < 6; i++)
            Burst(W(FinishX + Random.Range(-1f, 3f), Random.Range(1f, 5f)), Color.HSVToRGB(i / 6f, 0.7f, 1f), 10, 7f);
    }

    int Progress() => Mathf.Clamp(Mathf.FloorToInt(pos.x / FinishX * 100f), 0, 100);

    void Burst(Vector3 at, Color color, int count, float force)
    {
        Material m = Mat(color, true);
        for (int i = 0; i < count; i++)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(root.transform, false);
            go.transform.position = at;
            go.transform.localScale = Vector3.one * Random.Range(0.12f, 0.25f);
            go.transform.rotation = Random.rotation;
            var rend = go.GetComponent<Renderer>();
            rend.sharedMaterial = m;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            Vector2 dir = Random.insideUnitCircle.normalized * Random.Range(0.4f, 1f);
            shards.Add(new Shard
            {
                tr = go.transform,
                vel = new Vector3(dir.x * force, dir.y * force + 2f, Random.Range(-1f, 1f)),
                life = Random.Range(0.4f, 0.8f),
            });
        }
    }

    void Exhaust()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(root.transform, false);
        go.transform.position = cube.TransformPoint(new Vector3(-0.85f, -0.2f, 0f));
        go.transform.localScale = Vector3.one * Random.Range(0.1f, 0.2f);
        go.transform.rotation = Random.rotation;
        var rend = go.GetComponent<Renderer>();
        rend.sharedMaterial = Mat(Random.value < 0.5f ? new Color(1f, 0.6f, 0.15f) : new Color(1f, 0.9f, 0.3f), true);
        rend.shadowCastingMode = ShadowCastingMode.Off;
        shards.Add(new Shard
        {
            tr = go.transform,
            vel = new Vector3(Random.Range(-4f, -2f), Random.Range(-1f, 1.5f), 0f),
            life = Random.Range(0.2f, 0.35f),
        });
    }

    void UpdateEffects(float dt)
    {
        for (int i = shards.Count - 1; i >= 0; i--)
        {
            var s = shards[i];
            s.vel.y -= 20f * dt;
            s.tr.position += s.vel * dt;
            s.tr.Rotate(500f * dt, 300f * dt, 0f);
            if ((s.life -= dt) > 0f) continue;
            Destroy(s.tr.gameObject);
            shards.RemoveAt(i);
        }

        // 링은 빙글빙글, 배경은 천천히 색이 바뀜
        foreach (var t in triggers)
            if (t.kind == Kind.Orb && !t.used) t.tr.Rotate(0f, 0f, 180f * dt, Space.World);
        if (background != null)
            background.sharedMaterial.SetColor("_BaseColor", Color.HSVToRGB(Mathf.Repeat(Time.time * 0.03f, 1f), 0.55f, 0.35f));
    }

    // ---------- 레벨 만들기 ----------
    // x = 출발점에서 오른쪽 거리, y = 높이 (0 = 바닥 윗면, 모두 Origin 기준)
    void BuildLevel()
    {
        Color floor = new Color(0.2f, 0.3f, 0.75f);
        Color block = new Color(0.35f, 0.45f, 0.95f);

        var bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(bg.GetComponent<Collider>());
        bg.transform.SetParent(root.transform, false);
        bg.transform.position = W(FinishX * 0.5f, 5f) + new Vector3(0f, 0f, 12f);
        bg.transform.localScale = new Vector3(FinishX + 120f, 90f, 1f);
        background = bg.GetComponent<Renderer>();
        background.sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));   // 색이 계속 바뀌므로 공유하지 않음
        materials[new Color(0f, 0f, 0f, 0.123f)] = background.sharedMaterial;                       // 나갈 때 같이 정리
        background.shadowCastingMode = ShadowCastingMode.Off;

        // 1. 몸풀기 가시
        Floor(-20f, 78f, floor);
        Spike(12f, 0f);
        Spike(20f, 0f);
        Spike(27f, 0f); Spike(28f, 0f);

        // 2. 계단 블록 (틈마다 아래에 가시)
        Solid(34f, 38f, 1f, block);
        Solid(40f, 44f, 2f, block);
        Solid(46f, 50f, 3f, block);
        Spike(39f, 0f);
        Spike(45f, 0f);
        Spike(57f, 0f);

        // 3. 가시 세 개 + 점프대로 높은 발판에 올라타기
        Spike(64f, 0f); Spike(65f, 0f); Spike(66f, 0f);
        Pad(76f, 0f);
        Solid(80f, 96f, 2f, block);
        Spike(90f, 2f);

        // 4. 구덩이 위 분홍 링 두 개
        Floor(94f, 106f, floor);
        Orb(107f, 0.5f);
        Orb(112.5f, 0f);

        // 5. 블록 위 가시, 가시 세 개
        Floor(116f, 158f, floor);
        Spike(125f, 0f); Spike(126f, 0f);
        Solid(133f, 140f, 1f, block);
        Spike(137.5f, 1f);
        Spike(145f, 0f); Spike(146f, 0f); Spike(147f, 0f);

        // 6. 마지막 점프대 → 높은 발판
        Pad(157f, 0f);
        Solid(160f, 180f, 4f, block);
        Spike(171f, 4f);
        Floor(178f, FinishX + 40f, floor);
        Spike(190f, 0f);
        Spike(197f, 0f); Spike(198f, 0f);

        // 7. 배 구간: 초록 포털 → 천장(높이 10) 아래로 기둥 사이를 날아감 → 파란 포털
        Portal(204f, 1.6f, 3.2f, Kind.ShipPortal);
        Ceiling(206f, 298f, 10f, block);
        Pillar(214f, 216f, 5f, block);              // 위로 넘기
        Ceiling(224f, 226f, 4f, block);             // 아래로 빠지기
        Spike(230f, 0f); Spike(231f, 0f);           // 바닥에 붙어 가지 않도록
        Pillar(234f, 236f, 6f, block);
        Ceiling(244f, 246f, 5f, block);
        Pillar(252f, 262f, 2.5f, block);            // 좁은 터널 (2.5 ~ 7.5)
        Ceiling(252f, 262f, 7.5f, block);
        Pillar(270f, 272f, 6f, block);
        Spike(271f, 6f);
        Ceiling(282f, 284f, 4f, block);
        Spike(290f, 10f, true); Spike(291f, 10f, true);   // 천장에 매달린 가시
        Spike(293f, 0f);
        Portal(297f, 5f, 9.6f, Kind.CubePortal);

        // 8. 다시 큐브로 → 결승선
        Spike(306f, 0f);
        Spike(313f, 0f); Spike(314f, 0f);
        FinishLine(FinishX);
    }

    Vector3 W(float x, float y) => Origin + new Vector3(x, y, 0f);

    void Floor(float xMin, float xMax, Color color) => Solid(xMin, xMax, 0f, color, 6f);

    void Solid(float xMin, float xMax, float top, Color color, float thickness = 1f) => Block(xMin, xMax, top - thickness, top, color, true);

    // 바닥 윗면(0)에서 솟은 기둥
    void Pillar(float xMin, float xMax, float top, Color color) => Block(xMin, xMax, 0f, top, color, true);

    // 천장(위쪽 13까지)에서 bottom 높이까지 내려온 블록. 흰 줄은 아랫면에
    void Ceiling(float xMin, float xMax, float bottom, Color color) => Block(xMin, xMax, bottom, bottom < 10f ? 10f : 13f, color, false);

    void Block(float xMin, float xMax, float yMin, float yMax, Color color, bool stripOnTop)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Block";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(root.transform, false);
        // 파란 몸통은 흰 줄 바로 옆에서 끝냄 (두 면이 같은 높이에 겹치면 화면에서 지글지글 깜빡임)
        // 기둥끼리도 맞닿기만 하고 겹치지 않게 놓음 (바닥 0 / 천장 10 경계)
        const float strip = 0.1f;
        float bodyMin = stripOnTop ? yMin : yMin + strip;
        float bodyMax = stripOnTop ? yMax - strip : yMax;
        go.transform.position = W((xMin + xMax) * 0.5f, (bodyMin + bodyMax) * 0.5f);
        go.transform.localScale = new Vector3(xMax - xMin, bodyMax - bodyMin, 2f);
        go.GetComponent<Renderer>().sharedMaterial = Mat(color);
        solids.Add(new Bounds(new Vector3((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f, 0f), new Vector3(xMax - xMin, yMax - yMin, 1f)));

        // 테두리 (밝은 줄): 몸통보다 살짝 크게 해서 옆면·앞면도 겹치지 않게
        var edge = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(edge.GetComponent<Collider>());
        edge.transform.SetParent(root.transform, false);
        edge.transform.position = W((xMin + xMax) * 0.5f, stripOnTop ? yMax - strip * 0.5f : yMin + strip * 0.5f);
        edge.transform.localScale = new Vector3(xMax - xMin + 0.06f, strip, 2.06f);
        edge.GetComponent<Renderer>().sharedMaterial = Mat(Color.white, true);
    }

    // down = 천장에 거꾸로 매달린 가시 (top = 천장 아랫면 높이)
    void Spike(float x, float top, bool down = false)
    {
        var go = new GameObject("Spike", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(root.transform, false);
        go.transform.position = W(x, top);
        go.transform.rotation = down ? Quaternion.Euler(0f, 0f, 180f) : Quaternion.identity;
        go.transform.localScale = new Vector3(1f, 1f, 1.2f);
        go.GetComponent<MeshFilter>().sharedMesh = SpikeMesh();
        go.GetComponent<MeshRenderer>().sharedMaterial = Mat(new Color(0.95f, 0.25f, 0.3f));
        // 판정은 삼각형 안쪽 작은 상자 (억울하게 죽지 않도록)
        spikes.Add(new Bounds(new Vector3(x, down ? top - 0.3f : top + 0.3f, 0f), new Vector3(0.4f, 0.6f, 1f)));
    }

    // 세로로 긴 타원 포털. 판정은 위아래로 넉넉해서 높이와 상관없이 지나가면 바뀜
    void Portal(float x, float centerY, float height, Kind kind)
    {
        Color color = kind == Kind.ShipPortal ? new Color(0.4f, 1f, 0.5f) : new Color(0.3f, 0.85f, 1f);
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(root.transform, false);
        go.transform.position = W(x, centerY);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        go.transform.localScale = new Vector3(1.1f, 0.05f, height);
        go.GetComponent<Renderer>().sharedMaterial = Mat(color, true);
        var inner = GameObject.CreatePrimitive(PrimitiveType.Cylinder);   // 가운데 어두운 구멍 (더 두꺼워서 앞에 보임)
        Destroy(inner.GetComponent<Collider>());
        inner.transform.SetParent(go.transform, false);
        inner.transform.localScale = new Vector3(0.6f, 2f, 0.85f);
        inner.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.05f, 0.05f, 0.15f), true);
        triggers.Add(new Trigger { area = new Bounds(new Vector3(x, 5f, 0f), new Vector3(1.2f, 24f, 1f)), tr = go.transform, kind = kind });
    }

    void Pad(float x, float top)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(root.transform, false);
        go.transform.position = W(x, top + 0.1f);
        go.transform.localScale = new Vector3(0.9f, 0.2f, 1.2f);
        go.GetComponent<Renderer>().sharedMaterial = Mat(new Color(1f, 0.85f, 0.2f), true);
        triggers.Add(new Trigger { area = new Bounds(new Vector3(x, top + 0.3f, 0f), new Vector3(1f, 0.6f, 1f)), tr = go.transform, kind = Kind.Pad });
    }

    void Orb(float x, float y)
    {
        // 납작한 원기둥을 세워서 링처럼 보이게
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(root.transform, false);
        go.transform.position = W(x, y);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        go.transform.localScale = new Vector3(0.8f, 0.05f, 0.8f);
        go.GetComponent<Renderer>().sharedMaterial = Mat(new Color(1f, 0.45f, 0.85f), true);
        var core = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(core.GetComponent<Collider>());
        core.transform.SetParent(go.transform, false);
        core.transform.localScale = new Vector3(0.35f, 2f, 0.35f);
        core.GetComponent<Renderer>().sharedMaterial = Mat(Color.white, true);
        triggers.Add(new Trigger { area = new Bounds(new Vector3(x, y, 0f), new Vector3(1.8f, 1.8f, 1f)), tr = go.transform, kind = Kind.Orb });
    }

    void FinishLine(float x)
    {
        // 체크무늬 기둥
        for (int i = 0; i < 12; i++)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(root.transform, false);
            go.transform.position = W(x + (i % 2) * 0.5f, 0.25f + i * 0.5f);
            go.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);
            go.GetComponent<Renderer>().sharedMaterial = Mat(i % 2 == 0 ? Color.white : new Color(0.1f, 0.1f, 0.1f), true);
        }
    }

    Mesh SpikeMesh()
    {
        if (spikeMesh != null) return spikeMesh;
        // 밑변 가운데가 원점인 삼각기둥 (폭 1, 높이 1, 깊이 1). 면마다 꼭짓점을 따로 둬서 각진 그림자
        Vector3 l0 = new Vector3(-0.5f, 0f, -0.5f), r0 = new Vector3(0.5f, 0f, -0.5f), t0 = new Vector3(0f, 1f, -0.5f);
        Vector3 l1 = new Vector3(-0.5f, 0f, 0.5f), r1 = new Vector3(0.5f, 0f, 0.5f), t1 = new Vector3(0f, 1f, 0.5f);
        var v = new List<Vector3>();
        var tris = new List<int>();
        void Tri(Vector3 a, Vector3 b, Vector3 c) { int n = v.Count; v.Add(a); v.Add(b); v.Add(c); tris.Add(n); tris.Add(n + 1); tris.Add(n + 2); }
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(a, b, c); Tri(a, c, d); }
        Tri(l0, t0, r0);            // 앞
        Tri(r1, t1, l1);            // 뒤
        Quad(l1, t1, t0, l0);       // 왼쪽 비탈
        Quad(r0, t0, t1, r1);       // 오른쪽 비탈
        Quad(l0, r0, r1, l1);       // 바닥
        spikeMesh = new Mesh { name = "SpikePrism" };
        spikeMesh.SetVertices(v);
        spikeMesh.SetTriangles(tris, 0);
        spikeMesh.RecalculateNormals();
        spikeMesh.RecalculateBounds();
        return spikeMesh;
    }

    Material Mat(Color color, bool unlit = false)
    {
        Color key = unlit ? new Color(color.r, color.g, color.b, 0.999f) : color;
        if (materials.TryGetValue(key, out Material m)) return m;
        m = new Material(Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", color);
        materials[key] = m;
        return m;
    }

    // ---------- 플레이어 ----------
    void BuildPlayer()
    {
        cube = new GameObject("DashPlayer").transform;
        cube.SetParent(root.transform, false);

        Transform Part(Transform parent, Vector3 p, Vector3 s, Material m)
        {
            var f = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(f.GetComponent<Collider>());
            f.transform.SetParent(parent, false);
            f.transform.localPosition = p;
            f.transform.localScale = s;
            f.GetComponent<Renderer>().sharedMaterial = m;
            return f.transform;
        }

        // 큐브 몸통 + 앞면에 눈 두 개 + 입
        body = Part(cube, Vector3.zero, Vector3.one, Mat(new Color(0.3f, 0.9f, 1f)));
        body.name = "DashCube";
        Material dark = Mat(new Color(0.05f, 0.1f, 0.2f), true);
        Part(body, new Vector3(-0.2f, 0.15f, -0.5f), new Vector3(0.16f, 0.16f, 0.04f), dark);
        Part(body, new Vector3(0.2f, 0.15f, -0.5f), new Vector3(0.16f, 0.16f, 0.04f), dark);
        Part(body, new Vector3(0f, -0.18f, -0.5f), new Vector3(0.45f, 0.1f, 0.04f), dark);

        // 배: 납작한 선체 + 뾰족한 앞부분 + 꼬리 날개. 배 구간에서만 보이고 큐브가 작아져서 위에 탐
        ship = new GameObject("DashShip").transform;
        ship.SetParent(cube, false);
        Material hull = Mat(new Color(1f, 0.45f, 0.85f));
        Part(ship, new Vector3(0f, -0.22f, 0f), new Vector3(1.5f, 0.36f, 1f), hull);
        Part(ship, new Vector3(0.85f, -0.24f, 0f), new Vector3(0.3f, 0.22f, 0.8f), Mat(Color.white, true));
        Part(ship, new Vector3(-0.68f, 0.08f, 0f), new Vector3(0.22f, 0.36f, 0.3f), hull);
        ship.gameObject.SetActive(false);

        camAnchor = new GameObject("DashCamAnchor").transform;
        camAnchor.SetParent(root.transform, false);
    }

    void SetShip(bool on)
    {
        shipMode = on;
        ship.gameObject.SetActive(on);
        body.localScale = Vector3.one * (on ? 0.5f : 1f);
        body.localPosition = on ? new Vector3(-0.1f, 0.22f, 0f) : Vector3.zero;
    }

    // ---------- 화면 글자 ----------
    void BuildHud()
    {
        Transform canvas = gm.ui.selectPanel.transform.parent;
        Font font = gm.ui.bannerText.font;
        var group = UiKit.Group("SecretDashHud", canvas);
        UiKit.Stretch(group);
        hud = group.gameObject;

        // 위쪽 진행도 막대
        var barBg = UiKit.Image("ProgressBg", group, new Color(0f, 0f, 0f, 0.45f));
        barBg.raycastTarget = false;
        UiKit.Place(barBg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(700f, 22f));
        progressFill = UiKit.Image("Fill", barBg.transform, new Color(0.45f, 1f, 0.55f));
        progressFill.raycastTarget = false;
        var fr = progressFill.rectTransform;
        fr.anchorMin = Vector2.zero;
        fr.anchorMax = new Vector2(0f, 1f);
        fr.offsetMin = fr.offsetMax = Vector2.zero;

        topText = UiKit.Text("Top", group, font, "", 32, Color.white, TextAnchor.UpperCenter);
        UiKit.Place(topText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -90f), new Vector2(1200f, 50f));
        centerText = UiKit.Text("Center", group, font, "", 64, Color.white, TextAnchor.MiddleCenter);
        UiKit.Place(centerText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 140f), new Vector2(1400f, 400f));
        var hint = UiKit.Text("Hint", group, font, "Space / 클릭 점프 (누르고 있으면 연속 점프)   분홍 링: 닿은 채로 점프   배: 누르면 위로   R 처음부터   Esc 나가기", 26,
                              new Color(1f, 1f, 1f, 0.8f), TextAnchor.LowerCenter);
        UiKit.Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(1600f, 40f));
        foreach (var t in new[] { topText, centerText, hint })
        {
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.8f);
            o.effectDistance = new Vector2(2f, -2f);
        }
    }

    void ShowCenter(string text, float duration)
    {
        centerText.text = text;
        centerText.gameObject.SetActive(true);
        centerTimer = duration;
    }

    void UpdateHud(float dt)
    {
        int percent = Progress();
        progressFill.rectTransform.anchorMax = new Vector2(percent / 100f, 1f);
        topText.text = "<color=#FF7AD9>큐브 러너</color>   " + percent + "%   시도 " + attempts + "   최고 " + PlayerPrefs.GetInt(BestKey, 0) + "%";
        if (centerTimer > 0f && (centerTimer -= dt) <= 0f) centerText.gameObject.SetActive(false);
    }
}
