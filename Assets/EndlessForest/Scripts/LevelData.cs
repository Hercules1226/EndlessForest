using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

// ---------- 레벨 데이터 (Firebase에 저장되는 형태와 같음) ----------

// 한 웨이브에 나오는 몬스터 한 종류와 그 수
[Serializable]
public class WaveSpawn
{
    public string enemy;   // EnemyData 에셋 이름 (예: "Enemy_Slime")
    public int count;
}

[Serializable]
public class WaveDef
{
    public List<WaveSpawn> spawns = new List<WaveSpawn>();

    public int Total
    {
        get { int n = 0; if (spawns != null) foreach (var s in spawns) n += s.count; return n; }
    }

    public int CountOf(string enemy)
    {
        if (spawns == null) return 0;
        foreach (var s in spawns) if (s.enemy == enemy) return s.count;
        return 0;
    }

    public void SetCount(string enemy, int count)
    {
        if (spawns == null) spawns = new List<WaveSpawn>();
        int i = spawns.FindIndex(s => s.enemy == enemy);
        if (count <= 0) { if (i >= 0) spawns.RemoveAt(i); return; }   // 0마리는 저장하지 않음
        if (i >= 0) spawns[i].count = count;
        else spawns.Add(new WaveSpawn { enemy = enemy, count = count });
    }
}

// 레벨 난이도: 몬스터 체력·공격력·이동 속도에 곱하는 배율
public static class LevelDifficulty
{
    public const int Easy = 0, Normal = 1, Hard = 2, Hell = 3;

    public static readonly string[] Names = { "쉬움", "보통", "어려움", "지옥" };
    static readonly float[] Hp = { 0.7f, 1f, 1.4f, 2f };
    static readonly float[] Damage = { 0.6f, 1f, 1.3f, 1.7f };
    static readonly float[] Speed = { 0.9f, 1f, 1.1f, 1.2f };

    public static int Count => Names.Length;
    public static int Clamp(int d) => Mathf.Clamp(d, 0, Count - 1);
    public static string NameOf(int d) => Names[Clamp(d)];
    public static float HpOf(int d) => Hp[Clamp(d)];
    public static float DamageOf(int d) => Damage[Clamp(d)];
    public static float SpeedOf(int d) => Speed[Clamp(d)];

    public static string Describe(int d) =>
        "체력 x" + HpOf(d).ToString("0.##") + " · 공격 x" + DamageOf(d).ToString("0.##") + " · 속도 x" + SpeedOf(d).ToString("0.##");
}

[Serializable]
public class LevelData
{
    public const int MaxNameLength = 20;
    public const int MaxWaves = 50;
    public const int MaxPerType = 200;

    public string name;
    public string authorId;   // 만든 사람(기기) ID. 같은 사람만 덮어쓸 수 있음 (보안 규칙)
    public long updatedAt;
    public int difficulty = LevelDifficulty.Normal;   // 예전에 저장된(이 항목이 없는) 레벨은 '보통'
    public List<WaveDef> waves = new List<WaveDef>();

    public LevelData Clone() => JsonUtility.FromJson<LevelData>(JsonUtility.ToJson(this)).Normalized();

    // Firebase는 빈 목록을 저장하지 않으므로, 읽어 온 뒤 빈 곳을 채워 줌
    public LevelData Normalized()
    {
        if (waves == null) waves = new List<WaveDef>();
        difficulty = LevelDifficulty.Clamp(difficulty);
        for (int i = 0; i < waves.Count; i++)
        {
            if (waves[i] == null) waves[i] = new WaveDef();
            if (waves[i].spawns == null) waves[i].spawns = new List<WaveSpawn>();
            waves[i].spawns.RemoveAll(s => s == null || string.IsNullOrEmpty(s.enemy) || s.count <= 0);
        }
        return this;
    }

    // 저장/플레이 전에 확인. 문제가 없으면 null
    public string Validate()
    {
        if (string.IsNullOrWhiteSpace(LevelStore.ToKey(name))) return "레벨 이름을 입력해 주세요";
        if (waves == null || waves.Count == 0) return "웨이브가 하나도 없어요";
        for (int i = 0; i < waves.Count; i++)
            if (waves[i].Total <= 0) return "웨이브 " + (i + 1) + "에 몬스터가 없어요";
        return null;
    }
}

// ---------- Firebase Realtime Database에 레벨 저장/조회 ----------
// 저장 경로: /levels/{레벨 이름}
// Firebase 주소는 FirebaseLeaderboard의 Database Url을 같이 씀
public static class LevelStore
{
    public const string RootPath = "levels";
    const int TimeoutSeconds = 10;

    static string DatabaseUrl => FirebaseLeaderboard.Instance != null ? FirebaseLeaderboard.Instance.databaseUrl : "";
    public static bool IsConfigured => !string.IsNullOrWhiteSpace(DatabaseUrl);

    // Firebase 키에 쓸 수 없는 글자( . $ # [ ] / 제어문자 )를 뺀 이름
    public static string ToKey(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in (name ?? "").Trim())
            if (c >= 32 && c != 127 && ".$#[]/<>".IndexOf(c) < 0) sb.Append(c);
        string s = sb.ToString().Trim();
        return s.Length > LevelData.MaxNameLength ? s.Substring(0, LevelData.MaxNameLength) : s;
    }

    static string Url(string key = null, string query = "")
    {
        string url = DatabaseUrl.Trim().TrimEnd('/') + "/" + RootPath;
        if (key != null) url += "/" + Uri.EscapeDataString(key);
        return url + ".json" + query;
    }

    // 저장된 레벨 이름 목록 (shallow = 내용 없이 이름만 받아옴)
    public static IEnumerator List(Action<List<string>, string> done)
    {
        if (!IsConfigured) { done(null, "Firebase 주소가 설정되지 않았어요"); yield break; }
        using (var req = UnityWebRequest.Get(Url(null, "?shallow=true")))
        {
            req.timeout = TimeoutSeconds;
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success) { done(null, Describe(req)); yield break; }

            var names = new List<string>();
            try
            {
                if (FirebaseLeaderboard.MiniJson.Parse(req.downloadHandler.text) is Dictionary<string, object> d)
                    names.AddRange(d.Keys);
            }
            catch (Exception e) { done(null, "레벨 목록을 읽지 못했어요: " + e.Message); yield break; }

            names.Sort(StringComparer.CurrentCulture);
            done(names, null);
        }
    }

    public static IEnumerator Load(string key, Action<LevelData, string> done)
    {
        if (!IsConfigured) { done(null, "Firebase 주소가 설정되지 않았어요"); yield break; }
        using (var req = UnityWebRequest.Get(Url(key)))
        {
            req.timeout = TimeoutSeconds;
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success) { done(null, Describe(req)); yield break; }

            string text = req.downloadHandler.text;
            if (string.IsNullOrEmpty(text) || text == "null") { done(null, "레벨을 찾을 수 없어요"); yield break; }
            LevelData level;
            try { level = JsonUtility.FromJson<LevelData>(text).Normalized(); }
            catch (Exception e) { done(null, "레벨 데이터를 읽지 못했어요: " + e.Message); yield break; }
            if (string.IsNullOrEmpty(level.name)) level.name = key;
            done(level, null);
        }
    }

    // 레벨 이름을 키로 통째로 저장 (같은 이름이면 덮어씀 - 보안 규칙상 내가 만든 레벨만)
    public static IEnumerator Save(LevelData level, Action<string> done)
    {
        if (!IsConfigured) { done("Firebase 주소가 설정되지 않았어요"); yield break; }
        string problem = level.Validate();
        if (problem != null) { done(problem); yield break; }

        level.name = ToKey(level.name);
        level.authorId = FirebaseLeaderboard.PlayerId;
        level.updatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string json = JsonUtility.ToJson(level);

        using (var put = new UnityWebRequest(Url(level.name), "PUT"))
        {
            put.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
            put.downloadHandler = new DownloadHandlerBuffer();
            put.SetRequestHeader("Content-Type", "application/json");
            put.timeout = TimeoutSeconds;
            yield return put.SendWebRequest();

            if (put.result != UnityWebRequest.Result.Success)
            {
                if (put.responseCode == 401 || put.responseCode == 403)
                    done("저장이 거부됐어요. 다른 사람이 만든 같은 이름의 레벨이 있거나, DB 보안 규칙에 levels 항목이 없어요");
                else done(Describe(put));
                yield break;
            }
        }
        done(null);
    }

    static string Describe(UnityWebRequest req)
    {
        if (req.responseCode == 401 || req.responseCode == 403) return "Firebase 보안 규칙이 요청을 막았어요 (" + req.responseCode + ")";
        if (req.responseCode == 400) return "잘못된 요청이에요 (400)";
        return "네트워크 오류: " + req.error;
    }
}
