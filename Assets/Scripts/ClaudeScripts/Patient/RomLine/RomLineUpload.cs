using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// ★XR-ROM(선 실측) 측정 결과 · 상세 CSV · 개발용 로그를 회사 서버(AWS · 로그인 · 추나 결과와 같은 서버)로 보낸다.
///   11-16 처음엔 새 주소(/result/xrrom · xrrom.v1 JSON 통째)를 요청했다 → ★11-18 서버가 정한 규격으로 바꿨다(OneNote 사업화 «11월» · «9월» Result Log 표):
///     ① 결과 = 기존 <c>/result/chuna</c>(<see cref="ResultData"/> · VR 추나와 같은 표) — competenyUnit «ROM측정» · learnModule «경추ROM진단(XR)» ·
///        learnLevel1 (연습)/(평가)/(평가.미완료) · learnLevel2 = 결과 요약(VARCHAR 1000 안)
///     ② 로그 = 새 <c>/result/chuna/logdata</c>(<see cref="LogData"/> · logType «XR-ROM» · logData MediumText) — 한 판에 두 건:
///        comment «csv …» = 기기 상세 기록(romline CSV 줄) · comment «log …» = 개발용 로그(<see cref="RomLineDevLog"/> txt)
///   xrrom.v1 JSON은 <b>기기 큐 형식으로만</b> 남는다(점 좌표 · 기준 축 원본 — 서버로는 ①② 모양으로 바꿔 보낸다).
///
///   흐름: 세션이 바뀔 때마다(확인 · 탭 지우기 · 평가 점수 · 나갈 때) 기기 <c>persistentDataPath/upload_queue/xrrom_세션.json</c>을 덮어쓴다(끊겨도 남는다).
///        나갈 때와 다음 실행 때 큐를 보낸다. 한 판 = 세 건(결과 · csv · log) — 건마다 성공하면 <c>xrrom_세션.sent</c>에 적어 두어
///        중간에 끊겨도 보낸 건은 다시 안 보낸다. 세 건이 다 가면 판의 파일들을 <c>upload_queue/sent/</c>로 옮긴다(최근 100판 보관).
///        HTTP 오류 · 시간 초과 = 망 문제 → 남겨 두고 다음에(그 자리에서 멈춘다). 서버가 «Fail»로 답함 = 다시 보내도 같다 → <c>failed/</c>로 옮긴다.
///        로그인 정보가 없는 판(orgID · userId 없음)은 서버가 받지 않는다 → <c>nologin/</c>으로 옮긴다.
///   ★전송 스위치는 기본 <b>꺼짐</b>이다 — 서버 쪽 동작을 기기에서 «Success»로 확인한 뒤 켠다. 큐 파일은 꺼져 있어도 쌓인다.
///     켜기: <see cref="ServerReady"/>를 true로 바꿔 빌드하거나, 시험은 <c>adb shell setprop debug.coco.xrrom.upload 1</c> + 앱 재시작.
///   로그 [XR-ROM 전송].
/// </summary>
public static class RomLineUpload
{
    public const string ResultEndpoint = "/result/chuna";            // 기존 추나 결과 주소(VR과 같은 표)
    public const string LogEndpoint = "/result/chuna/logdata";       // 11-18 서버 신설(OneNote 11월 «Log Data 저장 API»)
    public const string Schema = "xrrom.v1";
    public const string Subject = "XR현훈추나";                      // OneNote 9월 «Log Data 내용 변경» subject
    public const string CompetencyUnit = "ROM측정";
    public const string LearnModule = "경추ROM진단(XR)";
    public const string LogType = "XR-ROM";                          // logdata 명세 «XR-ROM/VR-ROM»
    private static readonly bool ServerReady = false;       // ★기기에서 Success를 본 뒤 true(const로 두면 «접근할 수 없는 코드» 경고)
    private const int MaxQueueFiles = 300;                  // 오래된 것부터 버린다(기기 저장 공간)
    private const int MaxSentKept = 100;                    // 보낸 판 보관 수(sent/)
    private const int LearnLevel2Max = 1000;                // 서버 learnLevel2 VARCHAR(1000)
    private static readonly string[] Steps = { "result", "csv", "log" };
    private static bool flushing;

    public static string QueueDir => Path.Combine(Application.persistentDataPath, "upload_queue");

    public static bool Enabled
    {
        get
        {
            if (ServerReady) return true;
#if UNITY_ANDROID && !UNITY_EDITOR
            try { using (var sp = new AndroidJavaClass("android.os.SystemProperties")) return sp.CallStatic<string>("get", "debug.coco.xrrom.upload", "") == "1"; }
            catch (Exception) { return false; }
#else
            return false;
#endif
        }
    }

    /// <summary>세션 한 판의 현재 상태를 큐 파일로 덮어쓴다. 이벤트 때만 부른다(매 프레임 아님).</summary>
    public static void Save(Payload p)
    {
        try
        {
            Directory.CreateDirectory(QueueDir);
            string path = Path.Combine(QueueDir, "xrrom_" + p.sessionId + ".json");
            File.WriteAllText(path, JsonConvert.SerializeObject(p), new UTF8Encoding(false));
        }
        catch (Exception e) { Debug.LogWarning($"[XR-ROM 전송] ★큐 파일을 못 썼다({e.Message})"); }
    }

    /// <summary>큐를 보낸다. skipSessionId = 지금 진행 중인 판(아직 끝나지 않아 보내지 않는다). 동시에 두 번 돌지 않는다.</summary>
    public static async UniTaskVoid Flush(string skipSessionId, string why)
    {
        if (flushing) return;
        string[] files;
        try { files = Directory.Exists(QueueDir) ? Directory.GetFiles(QueueDir, "xrrom_*.json") : Array.Empty<string>(); }
        catch (Exception e) { Debug.LogWarning($"[XR-ROM 전송] 큐를 못 읽었다({e.Message})"); return; }
        if (files.Length == 0) return;
        Array.Sort(files, StringComparer.Ordinal);

        // 너무 쌓이면 오래된 것부터 버린다
        for (int i = 0; i < files.Length - MaxQueueFiles; i++)
        {
            try { File.Delete(files[i]); Debug.LogWarning($"[XR-ROM 전송] ★큐가 {MaxQueueFiles}개를 넘어 버렸다 — {Path.GetFileName(files[i])}"); } catch (Exception) { }
        }

        if (!Enabled) { Debug.Log($"[XR-ROM 전송] 꺼짐(기기 확인 전) — 큐 {files.Length}개는 기기에 남긴다({why})"); return; }
        if (AuthenticationService.Instance == null) { Debug.LogWarning("[XR-ROM 전송] AuthenticationService 없음 — 다음에 보낸다"); return; }

        flushing = true;
        int sent = 0, rejected = 0, skipped = 0;
        bool netDown = false;
        try
        {
            foreach (string f in files)
            {
                if (!File.Exists(f)) continue;
                string sid = Path.GetFileNameWithoutExtension(f).Substring("xrrom_".Length);
                if (!string.IsNullOrEmpty(skipSessionId) && sid == skipSessionId) continue;

                Payload p;
                try { p = JsonConvert.DeserializeObject<Payload>(File.ReadAllText(f, Encoding.UTF8)); }
                catch (Exception e) { p = null; Debug.LogWarning($"[XR-ROM 전송] ★큐 파일을 못 읽었다 {Path.GetFileName(f)}({e.Message})"); }
                if (p == null) { Park(sid, "failed"); rejected++; continue; }
                if (string.IsNullOrEmpty(p.orgID) || p.userId <= 0)
                {
                    Debug.LogWarning($"[XR-ROM 전송] ★로그인 정보 없음(orgID '{p.orgID}' · userId {p.userId}) — 서버가 받지 않는다 · nologin/로 {sid}");
                    Park(sid, "nologin"); skipped++; continue;
                }

                string marker = Path.Combine(QueueDir, "xrrom_" + sid + ".sent");
                string done = "";
                try { if (File.Exists(marker)) done = File.ReadAllText(marker); } catch (Exception) { }
                string logPath = Path.Combine(QueueDir, "xrrom_log_" + sid + ".txt");
                bool fileRejected = false;

                foreach (string step in Steps)
                {
                    if (done.Contains("[" + step + "]")) continue;
                    string endpoint, json, what;
                    if (step == "result")
                    {
                        endpoint = ResultEndpoint; json = JsonConvert.SerializeObject(ToResultData(p)); what = "결과";
                    }
                    else if (step == "csv")
                    {
                        if (p.rawCsv == null || p.rawCsv.Count == 0) { Mark(marker, step); continue; }
                        endpoint = LogEndpoint; json = JsonConvert.SerializeObject(ToLog(p, string.Join("\n", p.rawCsv), "csv")); what = $"CSV {p.rawCsv.Count}줄";
                    }
                    else
                    {
                        if (!File.Exists(logPath)) { Mark(marker, step); continue; }   // 개발용 로그가 없는 판(모인 줄이 없음)
                        string text;
                        try { text = File.ReadAllText(logPath, Encoding.UTF8); } catch (Exception) { Mark(marker, step); continue; }
                        endpoint = LogEndpoint; json = JsonConvert.SerializeObject(ToLog(p, text, "log")); what = $"로그 {text.Length}자";
                    }

                    string reply;
                    try { reply = await AuthenticationService.Instance.PostJsonRawAsync(endpoint, json); }
                    catch (Exception e)
                    {
                        Debug.LogWarning($"[XR-ROM 전송] ★실패 {sid} · {what} → {endpoint} — {e.Message} · 남겨 두고 다음에 다시");
                        netDown = true;
                        break;
                    }
                    reply = reply ?? "";
                    string brief = reply.Length > 120 ? reply.Substring(0, 120) + "…" : reply;
                    if (IsFail(reply))
                    {
                        Debug.LogWarning($"[XR-ROM 전송] ★서버가 거부 {sid} · {what} → {endpoint} · 응답 {brief} — failed/로(다시 보내도 같다)");
                        fileRejected = true;
                        break;
                    }
                    Mark(marker, step);
                    done += "[" + step + "]";
                    Debug.Log($"[XR-ROM 전송] 보냄 {sid} · {what} → {endpoint} · 응답 {brief}");
                }

                if (netDown) break;   // 서버 · 망 문제면 나머지도 실패한다 — 다음 기회에
                if (fileRejected) { Park(sid, "failed"); rejected++; continue; }
                Park(sid, "sent");
                sent++;
            }
        }
        finally { flushing = false; }
        TrimDir(Path.Combine(QueueDir, "sent"), MaxSentKept);
        Debug.Log($"[XR-ROM 전송] {why} — 보낸 판 {sent} · 거부 {rejected} · 로그인 없음 {skipped} · 망 {(netDown ? "★끊김(남김)" : "정상")} · 큐 {files.Length}");
    }

    private static void Mark(string marker, string step)
    {
        try { File.AppendAllText(marker, "[" + step + "]"); } catch (Exception) { }
    }

    /// <summary>서버 답 {"result":"Fail", "message":…}이면 거부다. 답을 못 풀면(형식 모름) 성공으로 본다 — HTTP 2xx는 이미 받았다.</summary>
    private static bool IsFail(string reply)
    {
        try
        {
            var o = JObject.Parse(reply);
            string r = (string)o["result"];
            return r != null && r.Trim().Equals("Fail", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception) { return false; }
    }

    /// <summary>판의 파일들(json · 개발용 로그)을 하위 폴더로 옮긴다 — 지우지 않고 남겨 adb로 꺼내 볼 수 있게. sent 표시는 지운다.</summary>
    private static void Park(string sid, string sub)
    {
        string dir = Path.Combine(QueueDir, sub);
        try { Directory.CreateDirectory(dir); } catch (Exception) { return; }
        foreach (string name in new[] { "xrrom_" + sid + ".json", "xrrom_log_" + sid + ".txt" })
        {
            string src = Path.Combine(QueueDir, name), dst = Path.Combine(dir, name);
            try { if (File.Exists(src)) { if (File.Exists(dst)) File.Delete(dst); File.Move(src, dst); } } catch (Exception) { }
        }
        try { File.Delete(Path.Combine(QueueDir, "xrrom_" + sid + ".sent")); } catch (Exception) { }
    }

    private static void TrimDir(string dir, int keepSessions)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            string[] files = Directory.GetFiles(dir, "xrrom_2*.json");   // 판 하나 = json 하나(이름 앞이 시각)
            if (files.Length <= keepSessions) return;
            Array.Sort(files, StringComparer.Ordinal);
            for (int i = 0; i < files.Length - keepSessions; i++)
            {
                string sid = Path.GetFileNameWithoutExtension(files[i]).Substring("xrrom_".Length);
                try { File.Delete(files[i]); File.Delete(Path.Combine(dir, "xrrom_log_" + sid + ".txt")); } catch (Exception) { }
            }
        }
        catch (Exception) { }
    }

    // ── 큐(xrrom.v1) → 서버 규격 ──────────────────────────────────────────
    private static ResultData ToResultData(Payload p)
    {
        int confirmed = 0;
        if (p.motions != null) foreach (var m in p.motions) if (m != null && m.confirmed) confirmed++;
        bool eval = p.mode == "evaluation";
        bool complete = p.status == "completed";
        return new ResultData
        {
            orgID = p.orgID,
            userId = p.userId,
            username = p.username,
            subject = Subject,
            competenyUnit = CompetencyUnit,       // ★서버 필드 철자 그대로(competenyUnit)
            learnModule = LearnModule,
            // ★11-18 사용자 «OneNote에서 준 규격에 맞춰야지» — 허용 값은 (연습) / (평가) / (평가.미완료)(마침표) 셋뿐이다.
            //   다 못 잰 실습은 규격에 따로 없어 (연습)으로 보내고, learnLevel2 맨 앞 «※ 미완료»로 구분한다.
            //   (VR 추나 TrainingResultUploader는 «·미완료» 가운뎃점이다 — 그쪽은 이번에 안 바꿨다)
            learnLevel1 = eval ? (complete ? "(평가)" : "(평가.미완료)") : "(연습)",
            learnLevel2 = Summary(p, confirmed, complete),
            totalCnt = "6",
            doneCnt = confirmed.ToString(),
            runtime = RuntimeSeconds(p).ToString(),
        };
    }

    private static LogData ToLog(Payload p, string text, string comment) => new LogData
    {
        orgID = p.orgID,
        userId = p.userId.ToString(),
        username = p.username,
        logType = LogType,
        logData = text,
        comment = comment + " " + p.sessionId,   // varchar(50) — «csv 20261118_101500_ab12cd34» = 28자
    };

    /// <summary>learnLevel2 — VR 결과 행처럼 «■ …» 한 덩이. 값 = 결과표와 같은 규칙(확인한 동작만) · 평가는 괄호에 실습값.</summary>
    private static string Summary(Payload p, int confirmed, bool complete)
    {
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var sb = new StringBuilder(512);
        if (!complete) sb.Append("※ 미완료(중도 종료) — 정식 결과 아님  ");
        bool eval = p.mode == "evaluation";
        var ev = p.evaluation;
        sb.Append(eval ? "■ XR-ROM 평가" : "■ XR-ROM 실습").Append(" · 확인 ").Append(confirmed).Append("/6");
        if (eval)
        {
            if (ev != null) sb.Append(" · ").Append(ev.score.ToString("F1", ci)).Append("점 · 평균 오차 ").Append(ev.meanError.ToString("F1", ci))
                              .Append("° · 실습 ").Append(ev.baselineAt).Append(" 기준");
            else sb.Append(" · 점수 없음");
        }
        sb.Append("  ■ 능동/압박(°)").Append(ev != null ? " · 괄호 = 실습" : "");
        if (p.motions != null)
        {
            for (int m = 0; m < p.motions.Count; m++)
            {
                var mo = p.motions[m];
                if (mo == null) continue;
                sb.Append(m == 0 ? " " : " · ").Append(mo.name).Append(' ');
                AppendAngle(sb, mo, mo.active, ev, m * 2, ci);
                sb.Append('/');
                AppendAngle(sb, mo, mo.pressure, ev, m * 2 + 1, ci);
            }
        }
        string s = sb.ToString();
        return s.Length <= LearnLevel2Max ? s : s.Substring(0, LearnLevel2Max - 1) + "…";
    }

    private static void AppendAngle(StringBuilder sb, Motion mo, Angle a, Evaluation ev, int slot, IFormatProvider ci)
    {
        bool on = mo.confirmed && a != null && a.valid;
        sb.Append(on ? a.angle.ToString("F1", ci) : "—");
        if (ev != null && ev.slots != null && slot < ev.slots.Count && ev.slots[slot] != null && ev.slots[slot].practice.HasValue)
            sb.Append('(').Append(ev.slots[slot].practice.Value.ToString("F1", ci)).Append(')');
    }

    private static int RuntimeSeconds(Payload p)
    {
        if (DateTimeOffset.TryParse(p.startedAt, out var a) && DateTimeOffset.TryParse(p.updatedAt, out var b) && b > a)
            return (int)Math.Round((b - a).TotalSeconds);
        return 0;
    }

    /// <summary>/result/chuna/logdata 요청(OneNote 11월 «Log Data 저장 API» 그대로 · 이름을 바꾸면 서버도 바꿔야 한다).</summary>
    [Serializable]
    public class LogData
    {
        public string orgID;      // 기관코드(기기 인증 때 받은 값)
        public string userId;     // 명세 Format String
        public string username;   // 사용자 이름(학생)
        public string logType;    // XR-ROM / VR-ROM
        public string logData;    // MediumText — CSV 줄 또는 개발용 로그 글
        public string comment;    // varchar(50) — «csv|log 세션번호»
    }

    // ── 큐 형식(xrrom.v1) — 기기에 남는 원본. 서버로는 위의 ResultData · LogData로 바꿔 보낸다. ──
    [Serializable]
    public class Payload
    {
        public string schema = Schema;
        public string sessionId;            // 판 하나(앱이 만든 GUID)
        public string status;               // in_progress · completed(6동작 확인) · exited(다 못 재고 나감)
        public string orgID;
        public int userId;
        public string username;
        public string deviceSN;
        public string appVersion;
        public string mode;                 // practice(실습) · evaluation(평가 = 재현성)
        public string startedAt, updatedAt; // ISO 8601 · 기기 시각 · 시간대 포함
        public Vec3 tipOffsetMm;            // 측정팁 끝 보정값(컨트롤러 기준 · mm)
        public Frame frame;                 // 환자 기준 축(양쪽 Tr로 세움) — 좌표를 다시 계산할 때 쓴다
        public List<Motion> motions = new List<Motion>(6);
        public Evaluation evaluation;       // 평가 모드에서 점수가 났을 때만 · 아니면 null
        public List<string> rawCsv;         // 기기 상세 기록(romline_*.csv와 같은 줄 · 첫 줄 = 머리글)
    }

    [Serializable] public class Vec3 { public float x, y, z; public Vec3(Vector3 v) { x = v.x; y = v.y; z = v.z; } public Vec3() { } }

    [Serializable]
    public class Frame
    {
        public bool valid;
        public Vec3 right, forward, up;     // 단위벡터 · 헤드셋 추적 공간(m)
        public bool sidesSwapped;
        public List<Point> baseline = new List<Point>(2);   // 양쪽 Tr
    }

    [Serializable]
    public class Point
    {
        public string phase;                // baseline · neutral · active · pressure · compare
        public string label;                // TrRight · TrLeft · Gl · Gn
        public Vec3 pos;                    // 헤드셋 추적 공간 좌표(m) — 판마다 원점이 다르다(기기가 정함). 판 안의 상대값만 뜻이 있다
    }

    [Serializable]
    public class Motion
    {
        public string code;                 // flexion · extension · lateral_right · lateral_left · rotation_right · rotation_left
        public string name;                 // 굴곡 · 신전 · 우측굴 · 좌측굴 · 우회전 · 좌회전
        public bool confirmed;              // 사용자가 트리거로 확인했다
        public Angle active, pressure;
        public List<Point> points = new List<Point>(7);
    }

    [Serializable]
    public class Angle
    {
        public bool valid;
        public float angle;                 // 표시값(°) — 결과표와 같은 값
        public float signedAngle;           // 부호 포함(면 법선 기준)
        public bool directionMatches;       // 동작 방향과 맞게 움직였다(false = 반대쪽으로 움직인 값)
        public float directAngle;           // 비교용 — 면으로 옮기지 않고 3차원에서 잰 각(°) · 없으면 NaN 대신 -1
    }

    [Serializable]
    public class Evaluation
    {
        public string baselineAt;           // 비교한 실습값을 저장한 때
        public float score;                 // 0~100
        public float meanError;             // 평균 오차(°)
        public List<Slot> slots = new List<Slot>(12);
    }

    [Serializable]
    public class Slot
    {
        public string code, kind;           // kind = active · pressure
        public float? practice, evaluation, error, score;   // 없으면 null
    }

    public static string Now() => DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz");
}
