using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

// 랭킹 한 줄 (Firebase에 저장되는 형태와 같음)
[Serializable]
public class LeaderboardEntry
{
    public string name;
    public string hero;
    public int wave;
    public int kills;
    public float time;
    public double score;    // 정렬 기준: 웨이브 우선, 같으면 처치 수
    public long updatedAt;  // 기록 시각 (Unix 초)

    [NonSerialized] public string playerId;

    public static double MakeScore(int wave, int kills) => wave * 100000.0 + Mathf.Min(kills, 99999);
}

// Firebase Realtime Database REST API로 최고기록을 저장/조회
// 저장 경로: /leaderboard/{playerId}  → 플레이어(기기)마다 개인 최고기록 1개만 유지
public class FirebaseLeaderboard : MonoBehaviour
{
    public static FirebaseLeaderboard Instance { get; private set; }

    [Tooltip("Firebase 콘솔 > Realtime Database 상단의 주소 (예: https://my-game-default-rtdb.firebaseio.com)")]
    public string databaseUrl = "";
    [Tooltip("DB 안의 저장 위치")] public string rootPath = "leaderboard";
    [Tooltip("랭킹에 보여 줄 인원")] public int topCount = 10;
    [Tooltip("요청 제한 시간(초)")] public int timeoutSeconds = 10;

    const string PlayerIdKey = "EF_PlayerId";
    const string PlayerNameKey = "EF_PlayerName";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(databaseUrl);

    // 기기마다 한 번 만들어 저장해 두는 고유 ID
    public static string PlayerId
    {
        get
        {
            string id = PlayerPrefs.GetString(PlayerIdKey, "");
            if (string.IsNullOrEmpty(id))
            {
                id = Guid.NewGuid().ToString("N");
                PlayerPrefs.SetString(PlayerIdKey, id);
                PlayerPrefs.Save();
            }
            return id;
        }
    }

    public static string SavedName
    {
        get => PlayerPrefs.GetString(PlayerNameKey, "");
        set { PlayerPrefs.SetString(PlayerNameKey, value); PlayerPrefs.Save(); }
    }

    void Awake() { Instance = this; }

    string Url(string path, string query = "")
    {
        string baseUrl = databaseUrl.Trim().TrimEnd('/');
        return baseUrl + "/" + path + ".json" + query;
    }

    // ---------- 조회 ----------

    // 상위 topCount명을 점수 높은 순으로 돌려줌. 실패하면 error에 이유가 담김
    public void FetchTop(Action<List<LeaderboardEntry>, string> done)
    {
        StartCoroutine(FetchTopRoutine(done));
    }

    IEnumerator FetchTopRoutine(Action<List<LeaderboardEntry>, string> done)
    {
        if (!IsConfigured) { done(null, "Firebase 주소가 설정되지 않았어요"); yield break; }

        string query = "?orderBy=" + UnityWebRequest.EscapeURL("\"score\"") + "&limitToLast=" + topCount;
        using (var req = UnityWebRequest.Get(Url(rootPath, query)))
        {
            req.timeout = timeoutSeconds;
            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                done(null, Describe(req));
                yield break;
            }

            var list = new List<LeaderboardEntry>();
            try
            {
                if (MiniJson.Parse(req.downloadHandler.text) is Dictionary<string, object> root)
                {
                    foreach (var pair in root)
                    {
                        if (!(pair.Value is Dictionary<string, object> d)) continue;
                        list.Add(new LeaderboardEntry
                        {
                            playerId = pair.Key,
                            name = GetString(d, "name"),
                            hero = GetString(d, "hero"),
                            wave = (int)GetNumber(d, "wave"),
                            kills = (int)GetNumber(d, "kills"),
                            time = (float)GetNumber(d, "time"),
                            score = GetNumber(d, "score"),
                            updatedAt = (long)GetNumber(d, "updatedAt"),
                        });
                    }
                }
            }
            catch (Exception e)
            {
                done(null, "랭킹 데이터를 읽지 못했어요: " + e.Message);
                yield break;
            }

            // 점수 높은 순 → 같으면 더 빨리 달성(생존 시간 짧은) 순 → 먼저 기록한 순
            list.Sort((a, b) =>
            {
                int c = b.score.CompareTo(a.score);
                if (c != 0) return c;
                c = a.time.CompareTo(b.time);
                return c != 0 ? c : a.updatedAt.CompareTo(b.updatedAt);
            });
            done(list, null);
        }
    }

    // ---------- 등록 ----------

    public enum SubmitResult { NewBest, NotBetter, Failed }

    // 내 개인 최고기록보다 좋을 때만 저장. previousBest에는 기존 기록(없으면 null)
    public void Submit(LeaderboardEntry entry, Action<SubmitResult, LeaderboardEntry, string> done)
    {
        StartCoroutine(SubmitRoutine(entry, done));
    }

    IEnumerator SubmitRoutine(LeaderboardEntry entry, Action<SubmitResult, LeaderboardEntry, string> done)
    {
        if (!IsConfigured) { done(SubmitResult.Failed, null, "Firebase 주소가 설정되지 않았어요"); yield break; }

        string path = rootPath + "/" + PlayerId;

        // 1) 기존 개인 기록 확인
        LeaderboardEntry previous = null;
        using (var get = UnityWebRequest.Get(Url(path)))
        {
            get.timeout = timeoutSeconds;
            yield return get.SendWebRequest();
            if (get.result != UnityWebRequest.Result.Success)
            {
                done(SubmitResult.Failed, null, Describe(get));
                yield break;
            }
            string text = get.downloadHandler.text;
            if (!string.IsNullOrEmpty(text) && text != "null")
                previous = JsonUtility.FromJson<LeaderboardEntry>(text);
        }

        if (previous != null && entry.score <= previous.score)
        {
            done(SubmitResult.NotBetter, previous, null);
            yield break;
        }

        // 2) 저장 (PUT = 해당 위치를 통째로 덮어씀)
        entry.updatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string json = JsonUtility.ToJson(entry);

        using (var put = new UnityWebRequest(Url(path), "PUT"))
        {
            put.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
            put.downloadHandler = new DownloadHandlerBuffer();
            put.SetRequestHeader("Content-Type", "application/json");
            put.timeout = timeoutSeconds;
            yield return put.SendWebRequest();

            if (put.result != UnityWebRequest.Result.Success)
            {
                done(SubmitResult.Failed, previous, Describe(put));
                yield break;
            }
        }
        done(SubmitResult.NewBest, previous, null);
    }

    // ---------- 도우미 ----------

    static string Describe(UnityWebRequest req)
    {
        if (req.responseCode == 401 || req.responseCode == 403) return "Firebase 보안 규칙이 요청을 막았어요 (" + req.responseCode + ")";
        if (req.responseCode == 400) return "잘못된 요청이에요. DB 규칙에 \".indexOn\": \"score\"가 있는지 확인하세요";
        return "네트워크 오류: " + req.error;
    }

    static string GetString(Dictionary<string, object> d, string key) =>
        d.TryGetValue(key, out var v) && v != null ? v.ToString() : "";

    static double GetNumber(Dictionary<string, object> d, string key) =>
        d.TryGetValue(key, out var v) && v is double n ? n : 0.0;

    // Firebase 응답 {"id":{...}} 처럼 키가 정해지지 않은 JSON은 JsonUtility로 못 읽어서 직접 파싱
    public static class MiniJson
    {
        public static object Parse(string json)
        {
            int i = 0;
            object result = ReadValue(json, ref i);
            return result;
        }

        static void SkipWs(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        static object ReadValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{') return ReadObject(s, ref i);
            if (c == '[') return ReadArray(s, ref i);
            if (c == '"') return ReadString(s, ref i);
            if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (s.Length - i >= 5 && string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            return ReadNumber(s, ref i);
        }

        static Dictionary<string, object> ReadObject(string s, ref int i)
        {
            var d = new Dictionary<string, object>();
            i++; // {
            while (true)
            {
                SkipWs(s, ref i);
                if (s[i] == '}') { i++; return d; }
                string key = ReadString(s, ref i);
                SkipWs(s, ref i);
                i++; // :
                d[key] = ReadValue(s, ref i);
                SkipWs(s, ref i);
                if (s[i] == ',') { i++; continue; }
                i++; // }
                return d;
            }
        }

        static List<object> ReadArray(string s, ref int i)
        {
            var list = new List<object>();
            i++; // [
            while (true)
            {
                SkipWs(s, ref i);
                if (s[i] == ']') { i++; return list; }
                list.Add(ReadValue(s, ref i));
                SkipWs(s, ref i);
                if (s[i] == ',') { i++; continue; }
                i++; // ]
                return list;
            }
        }

        static string ReadString(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++; // "
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c != '\\') { sb.Append(c); continue; }
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u': sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; break;
                    default: sb.Append(e); break; // \" \\ \/
                }
            }
            return sb.ToString();
        }

        static double ReadNumber(string s, ref int i)
        {
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            return double.Parse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
