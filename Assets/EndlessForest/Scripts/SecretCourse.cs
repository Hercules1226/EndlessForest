using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

// 비밀 플랫포머 코스. 캐릭터 선택 화면 제목을 21번 누르면 EasterEggs가 Enter()로 연다 (씬 수정 불필요)
// 숲 위 하늘 높이 옆에서 보는 코스를 코드로 만들고, 게임 상태는 CharacterSelect 그대로라 몬스터·웨이브는 움직이지 않음
//   A/D·←→ 이동, Space/W/↑ 점프, R 처음부터, Esc 나가기
public class SecretCourse : MonoBehaviour
{
    static readonly Vector3 Origin = new Vector3(0f, 300f, 0f);          // 코스 시작점 (숲 한참 위)
    static readonly Vector3 CamOffset = new Vector3(0f, 3.5f, -15f);     // 옆에서 살짝 내려다봄
    const float Gravity = 32f, MoveSpeed = 7.5f, JumpSpeed = 13f, PadSpeed = 26f;
    const float CoyoteTime = 0.1f, JumpBufferTime = 0.12f, FallLimit = -14f;
    const string BestKey = "SecretCourseBest";

    enum Kind { Solid, Mover, Crumble, Pad }

    class Block
    {
        public Kind kind;
        public Transform tr;
        public Collider col;
        public Renderer rend;
        public Vector3 home, a, b;      // Mover: a ↔ b 왕복
        public float period;
        public Vector3 delta;           // 이번 프레임에 움직인 양 (올라탄 플레이어도 같이 옮김)
        public float crumbleTimer = -1f, respawnTimer;
    }

    class Checkpoint { public Bounds area; public Vector3 spawn; public Renderer flag; public bool reached; }
    class Confetti { public Transform tr; public Vector3 vel; public float life; }

    GameManager gm;
    GameObject root, hud;
    Text topText, centerText;
    float centerTimer;

    readonly List<Block> blocks = new List<Block>();
    readonly Dictionary<Collider, Block> blockOf = new Dictionary<Collider, Block>();
    readonly List<Bounds> hazards = new List<Bounds>();
    readonly List<Checkpoint> checkpoints = new List<Checkpoint>();
    readonly List<Confetti> confetti = new List<Confetti>();
    readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
    Bounds goalArea;
    Transform trophy;

    // 플레이어
    GameObject playerGo;
    CharacterController controller;
    CharacterAnimator anim;
    Vector3 spawnPoint;
    float vy, coyote, jumpBuffer;
    bool padBoost;   // 점프대로 튀어 오르는 중에는 점프 키를 떼도 높이가 줄지 않음
    Block riding;

    float runTime;
    int falls;
    bool cleared;

    // 들어오기 전 카메라 상태 (나갈 때 되돌림)
    Vector3 savedCamPos, savedOffset;
    Quaternion savedCamRot;

    public bool IsActive => root != null;

    void Awake() { gm = GetComponent<GameManager>(); }

    // ---------- 들어가기 / 나가기 ----------
    public void Enter()
    {
        if (IsActive || gm == null || gm.State != GameState.CharacterSelect) return;
        if (gm.heroes == null || gm.heroes.Length == 0) return;

        gm.ui.selectPanel.SetActive(false);
        root = new GameObject("SecretCourse");
        BuildCourse();
        BuildHud();
        SpawnPlayer(gm.heroes[Random.Range(0, gm.heroes.Length)]);

        var follow = CameraFollow.Instance;
        if (follow != null)
        {
            savedCamPos = follow.transform.position;
            savedCamRot = follow.transform.rotation;
            savedOffset = follow.offset;
            follow.offset = CamOffset;
            follow.overrideTarget = playerGo.transform;
        }

        Restart();
        AudioManager.Music(MusicTrack.Secret);
        ShowCenter("<color=#FFD640>비밀 코스 발견!</color>\n<size=34>깃발을 지나 트로피까지 가 보세요</size>", 3f);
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

        Destroy(playerGo);
        Destroy(root);
        Destroy(hud);
        foreach (var m in materials.Values) Destroy(m);
        materials.Clear();
        blocks.Clear();
        blockOf.Clear();
        hazards.Clear();
        checkpoints.Clear();
        confetti.Clear();
        root = hud = playerGo = null;
        riding = null;

        gm.ui.ShowCharacterSelect(gm.heroes);
    }

    void Restart()
    {
        runTime = 0f;
        falls = 0;
        cleared = false;
        foreach (var c in checkpoints)
        {
            c.reached = false;
            c.flag.sharedMaterial = Mat(new Color(0.85f, 0.3f, 0.25f));
        }
        foreach (var b in blocks)
        {
            b.crumbleTimer = -1f;
            b.respawnTimer = 0f;
            b.col.enabled = b.rend.enabled = true;
            b.tr.position = b.home;
        }
        spawnPoint = W(2f, 0f);
        Respawn();
        var follow = CameraFollow.Instance;
        if (follow != null) follow.SnapTo(playerGo.transform.position + CamOffset, Quaternion.LookRotation(-CamOffset));
    }

    // ---------- 매 프레임 ----------
    void Update()
    {
        if (!IsActive) return;
        float dt = Time.deltaTime;
        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) { Exit(); return; }
        if (kb != null && kb.rKey.wasPressedThisFrame) { Restart(); return; }

        if (!cleared) runTime += dt;
        UpdateBlocks(dt);

        // 움직이는 발판에 올라타 있으면 발판과 같이 이동
        if (riding != null && riding.delta != Vector3.zero)
        {
            playerGo.transform.position += riding.delta;
            Physics.SyncTransforms();
        }

        UpdatePlayer(dt, kb);
        if (!cleared) CheckAreas();
        UpdateEffects(dt);
        UpdateHud(dt);
    }

    void UpdateBlocks(float dt)
    {
        foreach (var b in blocks)
        {
            b.delta = Vector3.zero;
            if (b.kind == Kind.Mover)
            {
                float t = 0.5f - 0.5f * Mathf.Cos(runTime * Mathf.PI * 2f / b.period);
                Vector3 next = Vector3.Lerp(b.a, b.b, t);
                b.delta = next - b.tr.position;
                b.tr.position = next;
            }
            else if (b.kind == Kind.Crumble)
            {
                if (b.crumbleTimer >= 0f)
                {
                    b.crumbleTimer -= dt;
                    b.tr.position = b.home + Random.insideUnitSphere * 0.06f;   // 부서지기 전에 덜덜 떨림
                    if (b.crumbleTimer < 0f)
                    {
                        b.col.enabled = b.rend.enabled = false;
                        b.tr.position = b.home;
                        b.respawnTimer = 2.2f;
                        if (riding == b) riding = null;
                    }
                }
                else if (b.respawnTimer > 0f && (b.respawnTimer -= dt) <= 0f)
                {
                    b.col.enabled = b.rend.enabled = true;
                }
            }
            else if (b.kind == Kind.Pad)
            {
                // 밟으면 납작해졌다가 다시 돌아옴
                Vector3 s = b.tr.localScale;
                s.y = Mathf.MoveTowards(s.y, 0.5f, dt * 2f);
                b.tr.localScale = s;
            }
        }
        Physics.SyncTransforms();
    }

    void UpdatePlayer(float dt, Keyboard kb)
    {
        float x = 0f;
        bool jumpPressed = false, jumpHeld = false;
        if (kb != null && !cleared)
        {
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) x -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x += 1f;
            jumpPressed = kb.spaceKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame;
            jumpHeld = kb.spaceKey.isPressed || kb.wKey.isPressed || kb.upArrowKey.isPressed;
        }

        bool grounded = controller.isGrounded;
        coyote = grounded ? CoyoteTime : coyote - dt;               // 발판에서 막 떨어진 직후에도 잠깐 점프 가능
        jumpBuffer = jumpPressed ? JumpBufferTime : jumpBuffer - dt; // 착지 직전에 누른 점프도 인정
        if (grounded && vy < 0f) vy = -2f;
        if (jumpBuffer > 0f && coyote > 0f)
        {
            vy = JumpSpeed;
            jumpBuffer = coyote = 0f;
            AudioManager.Play(Sfx.Jump);
            padBoost = false;
            riding = null;
        }

        if (vy <= 0f) padBoost = false;
        if (vy > 0f && !jumpHeld && !padBoost) vy -= Gravity * 1.3f * dt;        // 짧게 누르면 낮게 점프
        vy = Mathf.Max(vy - Gravity * dt, -30f);

        Vector3 pos = playerGo.transform.position;
        Vector3 move = new Vector3(x * MoveSpeed * dt, vy * dt, Origin.z - pos.z);   // 옆으로만 움직이도록 z 고정
        CollisionFlags flags = controller.Move(move);
        if ((flags & CollisionFlags.Above) != 0 && vy > 0f) vy = 0f;

        riding = controller.isGrounded ? FindGround() : null;
        if (riding != null)
        {
            if (riding.kind == Kind.Pad)
            {
                vy = PadSpeed;
                padBoost = true;
                AudioManager.Play(Sfx.Pad);
                riding.tr.localScale = new Vector3(riding.tr.localScale.x, 0.2f, riding.tr.localScale.z);
                riding = null;
            }
            else if (riding.kind == Kind.Crumble && riding.crumbleTimer < 0f)
            {
                riding.crumbleTimer = 0.45f;
            }
        }

        if (x != 0f) playerGo.transform.rotation = Quaternion.LookRotation(new Vector3(x, 0f, 0f));
        if (anim != null && anim.HasAnimator) anim.SetSpeed(x != 0f && controller.isGrounded ? 1f : 0f);

        if (playerGo.transform.position.y < Origin.y + FallLimit) Die();
    }

    Block FindGround()
    {
        Bounds pb = controller.bounds;
        float r = controller.radius * 0.9f * playerGo.transform.lossyScale.x;
        var hits = Physics.SphereCastAll(pb.center, r, Vector3.down, pb.extents.y - r + 0.3f, ~0, QueryTriggerInteraction.Ignore);
        foreach (var h in hits)
            if (blockOf.TryGetValue(h.collider, out Block b) && b.col.enabled) return b;
        return null;
    }

    void CheckAreas()
    {
        Bounds pb = controller.bounds;
        pb.Expand(-0.1f);
        foreach (var h in hazards)
            if (h.Intersects(pb)) { Die(); return; }

        for (int i = 0; i < checkpoints.Count; i++)
        {
            var c = checkpoints[i];
            if (c.reached || !c.area.Intersects(pb)) continue;
            c.reached = true;
            c.flag.sharedMaterial = Mat(new Color(0.35f, 0.85f, 0.35f));
            spawnPoint = c.spawn;
            AudioManager.Play(Sfx.Checkpoint, 1f, 0f);
            ShowCenter("체크포인트 " + (i + 1) + "!", 1.2f);
        }

        if (goalArea.Intersects(pb)) Clear();
    }

    void Die()
    {
        falls++;
        AudioManager.Play(Sfx.Fall);
        CameraFollow.Shake(0.35f, 0.25f);
        Respawn();
        string[] lines = { "앗!", "으악!", "다시!", "괜찮아요, 아무도 못 봤어요", "숲보다 하늘이 더 무섭네요" };
        ShowCenter(lines[Random.Range(0, lines.Length)], 1f);
    }

    void Respawn()
    {
        // 발바닥이 발판 바로 위에 오도록 캐릭터 기준점 보정
        float footLocal = (controller.center.y - controller.height * 0.5f) * playerGo.transform.lossyScale.y;
        playerGo.transform.SetPositionAndRotation(spawnPoint + Vector3.up * (0.05f - footLocal), Quaternion.LookRotation(Vector3.right));
        Physics.SyncTransforms();
        vy = coyote = jumpBuffer = 0f;
        padBoost = false;
        riding = null;
    }

    void Clear()
    {
        cleared = true;
        AudioManager.Play(Sfx.Clear, 1f, 0f);
        float best = PlayerPrefs.GetFloat(BestKey, 0f);
        bool record = best <= 0f || runTime < best;
        if (record) { PlayerPrefs.SetFloat(BestKey, runTime); PlayerPrefs.Save(); best = runTime; }

        string msg = "<color=#FFD640>클리어!</color>\n<size=36>기록 " + FormatTime(runTime) + "   떨어진 횟수 " + falls + "</size>";
        msg += record ? "\n<size=30><color=#7FD67F>새 최고 기록!</color></size>" : "\n<size=30>최고 기록 " + FormatTime(best) + "</size>";
        msg += "\n<size=26>[R] 다시 도전   [Esc] 돌아가기</size>";
        ShowCenter(msg, float.MaxValue);
        CameraFollow.Shake(0.25f, 0.4f);

        // 색종이 폭죽
        for (int i = 0; i < 50; i++)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(root.transform, false);
            go.transform.position = trophy.position + Vector3.up;
            go.transform.localScale = Vector3.one * 0.18f;
            go.transform.rotation = Random.rotation;
            var rend = go.GetComponent<Renderer>();
            rend.sharedMaterial = Mat(Color.HSVToRGB(Random.value, 0.7f, 1f), true);
            rend.shadowCastingMode = ShadowCastingMode.Off;
            Vector2 dir = Random.insideUnitCircle;
            confetti.Add(new Confetti
            {
                tr = go.transform,
                vel = new Vector3(dir.x * 7f, Random.Range(7f, 14f), dir.y * 3f),
                life = Random.Range(1.5f, 2.5f),
            });
        }
    }

    void UpdateEffects(float dt)
    {
        if (trophy != null) trophy.Rotate(0f, 90f * dt, 0f, Space.World);
        for (int i = confetti.Count - 1; i >= 0; i--)
        {
            var c = confetti[i];
            c.vel.y -= 18f * dt;
            c.tr.position += c.vel * dt;
            c.tr.Rotate(400f * dt, 250f * dt, 0f);
            if ((c.life -= dt) > 0f) continue;
            Destroy(c.tr.gameObject);
            confetti.RemoveAt(i);
        }
    }

    // ---------- 코스 만들기 ----------
    // x = 오른쪽으로 진행 거리, y = 발판 윗면 높이 (모두 Origin 기준)
    void BuildCourse()
    {
        Color grass = new Color(0.45f, 0.72f, 0.35f);
        Color wood = new Color(0.62f, 0.45f, 0.28f);
        Color stone = new Color(0.6f, 0.6f, 0.65f);

        // 1. 출발 + 징검다리
        Plat(-2f, 10f, 0f, grass);
        Plat(13f, 16f, 0f, grass);
        Plat(19f, 21.5f, 1f, wood);
        Plat(24.5f, 27f, 2f, wood);
        Plat(30f, 34f, 1f, grass);

        // 2. 가시 밭 + 체크포인트 1
        Plat(37f, 54f, 0f, grass);
        Spike(41.5f, 0f, 1.4f);
        Spike(46.5f, 0f, 1.4f);
        Spike(48f, 0f, 1.4f);
        Flag(52f, 0f);

        // 3. 움직이는 발판 (좌우 → 위아래)
        Mover(57.5f, 0f, 66.5f, 0f, 3f, 3.5f, stone);
        Plat(70f, 73f, 0f, grass);
        Mover(77f, 0f, 77f, 6f, 3f, 3f, stone);
        Plat(81f, 85f, 6f, grass);

        // 4. 좁은 발판 + 체크포인트 2
        Plat(88.5f, 90f, 6.5f, wood);
        Plat(93.5f, 95f, 7f, wood);
        Plat(98.5f, 100f, 5.5f, wood);
        Plat(103f, 110f, 4f, grass);
        Spike(106.5f, 4f, 1f);
        Flag(108.5f, 4f);

        // 5. 밟으면 무너지는 발판
        for (int i = 0; i < 4; i++) Crumble(112.5f + i * 4.5f, 4f - i * 0.5f);

        // 6. 점프대로 높이 뛰어 골인
        Plat(129f, 136f, 2f, grass);
        Pad(133.5f, 2f);
        Plat(139f, 142f, 10f, wood);
        Plat(145f, 154f, 10f, grass);
        Trophy(150f, 10f);
    }

    Vector3 W(float x, float y) => Origin + new Vector3(x, y, 0f);

    Block MakeBlock(Kind kind, float xMin, float xMax, float top, Color color, float thickness = 1f)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = kind.ToString();
        go.transform.SetParent(root.transform, false);
        go.transform.position = W((xMin + xMax) * 0.5f, top - thickness * 0.5f);
        go.transform.localScale = new Vector3(xMax - xMin, thickness, 3f);
        var b = new Block
        {
            kind = kind,
            tr = go.transform,
            col = go.GetComponent<Collider>(),
            rend = go.GetComponent<Renderer>(),
            home = go.transform.position,
        };
        b.rend.sharedMaterial = Mat(color);
        blocks.Add(b);
        blockOf[b.col] = b;
        return b;
    }

    void Plat(float xMin, float xMax, float top, Color color) => MakeBlock(Kind.Solid, xMin, xMax, top, color);

    void Mover(float x1, float y1, float x2, float y2, float width, float period, Color color)
    {
        var b = MakeBlock(Kind.Mover, x1 - width * 0.5f, x1 + width * 0.5f, y1, color, 0.6f);
        b.a = b.home;
        b.b = b.home + new Vector3(x2 - x1, y2 - y1, 0f);
        b.period = period;
    }

    void Crumble(float x, float top) => MakeBlock(Kind.Crumble, x - 1.25f, x + 1.25f, top, new Color(0.85f, 0.7f, 0.45f), 0.5f);

    void Pad(float x, float top)
    {
        // 점프대: 발판 위에 얹힌 노란 판
        var b = MakeBlock(Kind.Pad, x - 1f, x + 1f, top + 0.25f, new Color(1f, 0.85f, 0.2f), 0.25f);
        b.tr.localScale = new Vector3(2f, 0.5f, 2f);
        b.tr.position = W(x, top + 0.25f);
        b.home = b.tr.position;
    }

    void Spike(float x, float top, float width)
    {
        // 45도 돌린 빨간 상자를 반쯤 묻어서 가시처럼 보이게
        int count = Mathf.Max(1, Mathf.RoundToInt(width / 0.55f));
        float step = width / count;
        float size = step * 0.71f;   // 45도 돌리면 대각선 = step
        for (int i = 0; i < count; i++)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Spike";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(root.transform, false);
            go.transform.position = W(x - width * 0.5f + step * (i + 0.5f), top + step * 0.2f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, 45f);
            go.transform.localScale = new Vector3(size, size, 2.6f);
            go.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.85f, 0.15f, 0.15f));
        }
        hazards.Add(new Bounds(W(x, top + step * 0.35f), new Vector3(width * 0.85f, step * 0.7f, 4f)));
    }

    void Flag(float x, float top)
    {
        var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(pole.GetComponent<Collider>());
        pole.transform.SetParent(root.transform, false);
        pole.transform.position = W(x, top + 1.25f);
        pole.transform.localScale = new Vector3(0.12f, 1.25f, 0.12f);
        pole.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.9f, 0.9f, 0.9f));

        var flag = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(flag.GetComponent<Collider>());
        flag.transform.SetParent(root.transform, false);
        flag.transform.position = W(x + 0.45f, top + 2.2f);
        flag.transform.localScale = new Vector3(0.8f, 0.5f, 0.05f);

        checkpoints.Add(new Checkpoint
        {
            area = new Bounds(W(x, top + 1.5f), new Vector3(1.5f, 3f, 4f)),
            spawn = W(x, top),
            flag = flag.GetComponent<Renderer>(),
        });
    }

    void Trophy(float x, float top)
    {
        var t = new GameObject("Trophy").transform;
        t.SetParent(root.transform, false);
        t.position = W(x, top);
        Material gold = Mat(new Color(1f, 0.8f, 0.2f));

        void Part(PrimitiveType type, Vector3 pos, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(t, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = gold;
        }
        Part(PrimitiveType.Cube, new Vector3(0f, 0.15f, 0f), new Vector3(0.9f, 0.3f, 0.9f));       // 받침
        Part(PrimitiveType.Cylinder, new Vector3(0f, 0.6f, 0f), new Vector3(0.2f, 0.3f, 0.2f));    // 손잡이
        Part(PrimitiveType.Cylinder, new Vector3(0f, 1.3f, 0f), new Vector3(0.9f, 0.45f, 0.9f));   // 컵
        Part(PrimitiveType.Sphere, new Vector3(0.55f, 1.35f, 0f), new Vector3(0.35f, 0.5f, 0.15f)); // 귀
        Part(PrimitiveType.Sphere, new Vector3(-0.55f, 1.35f, 0f), new Vector3(0.35f, 0.5f, 0.15f));
        trophy = t;
        goalArea = new Bounds(W(x, top + 1f), new Vector3(1.6f, 2.5f, 4f));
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
    void SpawnPlayer(HeroData hero)
    {
        playerGo = Instantiate(hero.prefab);
        playerGo.name = "SecretRunner";
        // 전투용 조작은 끄고 이 스크립트가 직접 움직임 (꺼 두면 몬스터·하트 쪽에서도 신경 쓰지 않음)
        var pc = playerGo.GetComponent<PlayerController>();
        if (pc != null) pc.enabled = false;
        controller = playerGo.GetComponent<CharacterController>();
        anim = playerGo.GetComponent<CharacterAnimator>();
    }

    // ---------- 화면 글자 ----------
    void BuildHud()
    {
        Transform canvas = gm.ui.selectPanel.transform.parent;
        Font font = gm.ui.bannerText.font;
        var group = UiKit.Group("SecretCourseHud", canvas);
        UiKit.Stretch(group);
        hud = group.gameObject;

        topText = UiKit.Text("Top", group, font, "", 36, Color.white, TextAnchor.UpperCenter);
        UiKit.Place(topText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -60f), new Vector2(1200f, 60f));
        centerText = UiKit.Text("Center", group, font, "", 64, Color.white, TextAnchor.MiddleCenter);
        UiKit.Place(centerText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1400f, 400f));
        var hint = UiKit.Text("Hint", group, font, "A/D 이동   Space 점프 (길게 누르면 높이)   R 처음부터   Esc 나가기", 26,
                              new Color(1f, 1f, 1f, 0.8f), TextAnchor.LowerCenter);
        UiKit.Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(1400f, 40f));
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
        topText.text = "<color=#FFD640>비밀 코스</color>   " + FormatTime(runTime) + "   떨어진 횟수 " + falls;
        if (centerTimer > 0f && (centerTimer -= dt) <= 0f) centerText.gameObject.SetActive(false);
    }

    static string FormatTime(float seconds)
    {
        int m = Mathf.FloorToInt(seconds / 60f);
        return m.ToString("00") + ":" + (seconds - m * 60f).ToString("00.00");
    }
}
