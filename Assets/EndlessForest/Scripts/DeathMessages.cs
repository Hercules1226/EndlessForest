using System;
using UnityEngine;
using Random = UnityEngine.Random;

// 게임 오버 화면에 띄울 "어떻게 쓰러졌는지" 문구와 한 줄 코멘트(이스터에그 포함)를 만듦
public static class DeathMessages
{
    // 공격 방식별 사망 문구. {0} = 몬스터 이름(조사 포함 처리 전 원래 이름)
    static readonly string[] ContactLines =
    {
        "{0}에게 붙잡혀 쓰러졌습니다",
        "{0}의 공격을 피하지 못했습니다",
        "{0}에게 둘러싸여 쓰러졌습니다",
    };
    static readonly string[] ArrowLines =
    {
        "{0}의 화살에 맞아 쓰러졌습니다",
        "{0}의 저격에 쓰러졌습니다",
        "어디선가 날아온 {0}의 화살에 맞았습니다",
    };
    static readonly string[] ChargeLines =
    {
        "{0}의 돌진에 들이받혀 쓰러졌습니다",
        "{0}에게 정면으로 치였습니다",
    };
    static readonly string[] SlamLines =
    {
        "{0}의 내려찍기에 깔려 쓰러졌습니다",
        "{0}의 내려찍기 범위 안에 서 있었습니다",
    };

    // 아주 드물게(2%) 나오는 엉뚱한 사망 문구
    static readonly string[] RareLines =
    {
        "{0}에게 쓰러졌습니다. {0}{1} 기뻐 보입니다",
        "{0}에게 쓰러졌습니다... 라고 숲의 다람쥐가 전했습니다",
        "{0}에게 쓰러졌습니다. 다음엔 대시 버튼을 눌러 보세요",
    };

    // 평범한 한 줄 코멘트
    static readonly string[] Quips =
    {
        "숲은 아직 끝나지 않았어요",
        "다음 웨이브는 조금 더 버틸 수 있을 거예요",
        "숨 고르고, 한 번 더!",
        "숲의 몬스터들이 당신을 기억할 거예요",
    };

    // 화면 위쪽 큰 줄: 어떻게 쓰러졌는지
    public static string Cause(Health health)
    {
        DamageInfo hit = health.LastHit;
        string name = string.IsNullOrEmpty(hit.attacker) ? "알 수 없는 무언가" : hit.attacker;

        if (Random.value < 0.02f)
            return Format(Pick(RareLines), name);

        string[] pool = hit.kind switch
        {
            DamageKind.Arrow => ArrowLines,
            DamageKind.BossCharge => ChargeLines,
            DamageKind.BossSlam => SlamLines,
            DamageKind.Contact => ContactLines,
            _ => null,
        };
        if (pool == null) return "<i>무언가</i>에게 쓰러졌습니다";

        string line = Format(Pick(pool), name);
        // 체력이 가득 찬 상태에서 한 방에 쓰러졌다면
        if (health.LastHitHpBefore >= health.maxHp - 0.01f) line += " <color=#FF6A50>(한 방!)</color>";
        return line;
    }

    // 결과 아래 작은 줄: 한 줄 코멘트. 특별한 조건을 만족하면 이스터에그 문구가 나옴
    public static string Quip(Health health, int wave, int kills, float seconds)
    {
        int s = Mathf.FloorToInt(seconds);
        DateTime today = DateTime.Now;
        var upgrades = HeartUpgrades.Instance;

        // 숫자 이스터에그 (우선순위 순)
        if (kills == 404) return "처치 404 — 플레이어를 찾을 수 없습니다";
        if (kills == 42) return "42 — 삶, 우주, 그리고 모든 것에 대한 해답";
        if (kills == 777) return "처치 777 — 잭팟! (아무것도 안 나와요)";
        if (s == 13 * 60 + 37) return "13:37 — 진정한 1337 생존자";
        if (kills == 0 && s < 15) return "기록: 숲 입장 후 순삭";
        if (kills == 0) return "무기는... 장식이었나요?";
        if (kills == 1) return "적어도 한 마리는 데려갔어요";
        if (kills == 100) return "처치 100 — 딱 떨어지는 숫자에서 멈추다니, 깔끔하네요";

        // 상황 이스터에그
        if (upgrades != null && upgrades.GoldenHeartsBought > upgrades.GoldenHearts)
            return "황금 하트도 두 번은 못 살려 줘요";
        if (upgrades != null && upgrades.Hearts >= 15)
            return "하트를 " + upgrades.Hearts + "개나 아껴 두고 쓰러지다니... 아끼다 숲 된다";
        if (health.LastHitHpBefore > 0f && health.LastHitHpBefore <= health.maxHp * 0.05f)
            return "체력 " + Mathf.CeilToInt(health.LastHitHpBefore) + "에서 버티다가... 아까워라!";
        if (health.LastHit.fromBoss && wave % 10 == 0) return "보스는 다음에 꼭 이겨 봐요";

        // 날짜 이스터에그
        if (today.Month == 4 && today.Day == 1) return "만우절이니까 사실 살아 있... 아니요, 쓰러졌어요";
        if (today.Month == 12 && (today.Day == 24 || today.Day == 25)) return "크리스마스에도 숲은 쉬지 않아요";
        if (today.Month == 10 && today.Day == 31) return "오늘 밤엔 몬스터가 조금 더 많아 보이네요";

        return Pick(Quips);
    }

    static string Pick(string[] arr) => arr[Random.Range(0, arr.Length)];

    // {1}에는 {0} 뒤에 붙을 주격 조사(이/가)를 넣음
    static string Format(string template, string name) => string.Format(template, name, Josa(name, "이", "가"));

    // 받침 유무로 조사를 고름 (한글이 아니면 받침 없는 쪽)
    static string Josa(string word, string withFinal, string withoutFinal)
    {
        if (string.IsNullOrEmpty(word)) return withoutFinal;
        char c = word[word.Length - 1];
        if (c < 0xAC00 || c > 0xD7A3) return withoutFinal;
        return (c - 0xAC00) % 28 != 0 ? withFinal : withoutFinal;
    }
}
