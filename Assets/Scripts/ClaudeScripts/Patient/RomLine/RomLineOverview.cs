using TMPro;
using UnityEngine;

/// <summary>
/// ★XR-ROM 측정 전 개요(2026-11-23 신설 · ★2026-11-30 개편 — 시안 D:/CoCoChuna_문서/XR-ROM_시안/CoCoChuna_XR-ROM_측정전개요_개편_시안_V0.5_20261127).
/// 벽면UI 판(<see cref="RomLineView.Panel"/>) 위에 불투명 판을 덮어 쪽을 그린다.
///   · 실습 = 실습 안내 → 위치정렬 → 자세정렬(3쪽) · 평가 = 평가 안내 한 쪽. 어느 쪽을 어떤 순서로 보일지는 <see cref="RomLineSession"/>이 정한다(여기는 «종류»만 안다).
///   · 종전 조작법 · 포인팅 위치 쪽 · 자세정렬 쪽마다 체크 · 안내 음성 · 우측 상단 잠금 알약은 없앴다(11-27 사용자 확정). 종전 코드는 git e5723a23.
///   · 자세정렬 그림 = Blender로 미리 렌더한 c9 프레임(Resources/RomLine/Overview/posture{1..3}/a{00}) — 바른 자세만.
///     허리 · 가슴 어깨 = 마지막 장(a14) 정지 · 어깨 고정 = 24장 반복(12fps).
///   · 입력 · 상태는 <see cref="RomLineSession"/>이 갖고, 여기는 그리기만 한다(Render = 상태가 바뀔 때만 · Tick = 프레임 넘기기만).
/// ★Build는 <see cref="RomLineOcclusion.ApplyToWall"/> <b>앞</b>에 불러야 판 · 그림도 폐색 셰이더를 받는다(텍스처는 _MainTex 그대로).
/// ★Update 할당 금지(VR) — Tick은 텍스처 하나 바꾸기만 한다. 프레임 텍스처는 자세정렬 쪽을 처음 볼 때 한 번 읽는다.
/// </summary>
public class RomLineOverview
{
    /// <summary>쪽의 종류 — 순서는 RomLineSession.OpenOverview가 정한다.</summary>
    public const int KindPractice = 0, KindEval = 1, KindAlign = 2, KindPosture = 3, KindCount = 4;
    public const int MaxSteps = 3;
    private const float Fps = 12f;

    public static readonly string[] KindName = { "실습 안내", "평가 안내", "위치정렬", "자세정렬" };
    private static readonly string[] KindSub = { "", "", "환자와 마주 보고", "환자 자세를 확인하세요" };
    private static readonly string[] PostureHead = { "허리", "가슴 · 어깨", "어깨 고정" };
    /// <summary>자세정렬 문구 — 경추ROM측정.csv «자세정렬» 세 줄 그대로.</summary>
    public static readonly string[] PostureText =
    {
        "환자를 의자에 편하게 앉히고, 허리를 곧게 펴도록 안내해 주세요.",
        "가슴을 자연스럽게 펴고, 어깨의 힘은 편안히 빼도록 해 주세요.",
        "검사하는 동안 어깨가 따라 돌아가지 않도록 미리 일러 주세요.",
    };
    private const int StillFrame = 14, LoopCount = 24;   // 허리 · 가슴 어깨 = a14 한 장 · 어깨 고정 = a00~a23 반복

    // 색 — 실습 개요 규격(PracticeOverviewPanel)과 같다
    private static readonly Color CPanel = Hex(0x1F2023), CBox = Hex(0x2A2B2F), CBox3 = Hex(0x34363B), CNavy = Hex(0x2B3D54);
    private static readonly Color CTx = Hex(0xF2F3F5), CTx2 = Hex(0xA9B0BA), CBlue = Hex(0x5AA2FF), CYellow = Hex(0xFFF233);
    private static readonly Color CGreen = Hex(0x73E68C), CGreenBox = Hex(0x1E3A28), CWarn = Hex(0xFFB547), CExitBox = Hex(0x6B1F1F);
    private static readonly Color CWarnBox = new Color(0.35f, 0.22f, 0.05f, 1f);

    private RomLineView view;
    private Transform root;
    private readonly Transform[] pageRoot = new Transform[KindCount];
    private TextMeshPro numText, titleText, subText, footMid, warnText, askButtons;
    private Transform warnBack, askRoot;
    // 평가 안내 — 실습 기록 없음 알림 줄
    private Transform noBaseBack;
    private TextMeshPro noBaseText;
    // 위치정렬 — 아래 상태 칸
    private Transform aBoxEdge, aBoxFill;
    private TextMeshPro aMain, aSub;
    // 자세정렬 — 그림 셋(셋째만 움직인다)
    private readonly Material[] pImage = new Material[3];
    private Texture2D[] loop;
    private bool framesLoaded;
    private int shownFrame = -1, shownKind = -1;

    public bool Built => root != null;
    public bool Visible => root != null && root.gameObject.activeSelf;

    public void Build(RomLineView v, Transform panel)
    {
        view = v;
        root = new GameObject("측정 전 개요").transform;
        root.SetParent(panel, false);
        float W = RomLineView.PanelW, H = RomLineView.PanelH;
        Q(root, "바탕", 0f, 0f, W, H, CPanel, 10);

        // 머리 — 쪽 번호 원 · 제목 · 부제(11-27: 우측 상단 «측정 전 확인 — 조작 잠금» 알약 삭제)
        Q(root, "번호", -0.372f, 0.158f, 0.026f, 0.026f, CNavy, 11);
        numText = T(root, "1", 0.15f, CBlue, -0.372f, 0.158f, 0.03f, TextAlignmentOptions.Center, view.FontBold);
        titleText = T(root, "", 0.27f, CTx, -0.352f + 0.09f, 0.158f, 0.18f, TextAlignmentOptions.Left, view.FontBold);
        subText = T(root, "", 0.11f, CTx2, -0.20f + 0.1f, 0.152f, 0.2f, TextAlignmentOptions.Left, view.FontMedium);
        Q(root, "구분선", 0f, 0.135f, 0.75f, 0.0012f, CBox3, 11);

        for (int k = 0; k < KindCount; k++)
        {
            pageRoot[k] = new GameObject(KindName[k]).transform;
            pageRoot[k].SetParent(root, false);
        }
        BuildPractice(pageRoot[KindPractice]);
        BuildEval(pageRoot[KindEval]);
        BuildAlign(pageRoot[KindAlign]);
        BuildPosture(pageRoot[KindPosture]);

        // 바닥 — 동그라미(쪽) + 지금 할 조작
        footMid = T(root, "", 0.13f, CTx2, 0f, -0.166f, 0.5f, TextAlignmentOptions.Center, view.FontMedium);

        // 알림(2초) · 나가기 확인
        warnBack = Q(root, "알림", 0f, -0.137f, 0.17f, 0.026f, CWarnBox, 15);
        warnText = T(root, "", 0.13f, CWarn, 0f, -0.137f, 0.4f, TextAlignmentOptions.Center, view.FontBold, 16);
        askRoot = new GameObject("나가기 확인").transform;
        askRoot.SetParent(root, false);
        Q(askRoot, "테두리", 0f, 0f, 0.204f, 0.084f, new Color(1f, 0.55f, 0.55f, 1f), 16);
        Q(askRoot, "바탕", 0f, 0f, 0.2f, 0.08f, CExitBox, 17);
        T(askRoot, "정말 나갈까요?", 0.2f, CTx, 0f, 0.018f, 0.2f, TextAlignmentOptions.Center, view.FontBold, 18);
        // 11-24 확인 창 한 가지 방식 — [취소] [확인] · 기본 취소 · ◀▶ 고르기 · 트리거 실행
        askButtons = T(askRoot, "", 0.14f, CTx, 0f, -0.008f, 0.2f, TextAlignmentOptions.Center, view.FontBold, 18);
        T(askRoot, "[스틱] : 고르기 · [트리거] : 실행", 0.1f, CTx2, 0f, -0.03f, 0.2f, TextAlignmentOptions.Center, view.FontMedium, 18);

        root.gameObject.SetActive(false);
    }

    /// <summary>실습 안내(시안 V0.5 «나» 안) — 큰 글 한 문장 + 작은 글 한 줄.</summary>
    private void BuildPractice(Transform pg)
    {
        T(pg, "여섯 동작의 <color=#FFF233>가동 범위</color>를 측정합니다", 0.3f, CTx, 0f, 0.022f, 0.74f, TextAlignmentOptions.Center, view.FontBold);
        T(pg, "찍을 점과 조작은 컨트롤러 위 안내를 따르세요", 0.17f, CTx2, 0f, -0.036f, 0.74f, TextAlignmentOptions.Center, view.FontMedium);
    }

    /// <summary>평가 안내(시안 V0.5 «B» 안) — 평가의 목적 = 진단의 재현. 실습 기록이 없으면 주황 알림 줄(막지는 않는다).</summary>
    private void BuildEval(Transform pg)
    {
        T(pg, "<color=#FFF233>같은 환자</color>를 <color=#FFF233>바른 자세</color>로 앉히고", 0.27f, CTx, 0f, 0.064f, 0.74f, TextAlignmentOptions.Center, view.FontBold);
        T(pg, "실습과 <color=#FFF233>같은 과정</color>으로 다시 측정합니다", 0.27f, CTx, 0f, 0.016f, 0.74f, TextAlignmentOptions.Center, view.FontBold);
        T(pg, "실습의 진단을 그대로 재현하는지 봅니다", 0.16f, CTx2, 0f, -0.034f, 0.74f, TextAlignmentOptions.Center, view.FontMedium);
        noBaseBack = Q(pg, "실습 기록 없음", 0f, -0.086f, 0.62f, 0.032f, CWarnBox, 11);
        noBaseText = T(pg, "실습 기록이 없어 비교 결과가 나오지 않습니다 — 실습을 먼저 하세요", 0.13f, CWarn, 0f, -0.086f, 0.62f, TextAlignmentOptions.Center, view.FontBold);
    }

    /// <summary>
    /// 위치정렬(실습에만 · 판에서 한 번) — 왼쪽 컨트롤러 그림(노란 원 = 메타 로고 버튼) · 가운데 할 일 세 줄 · 오른쪽 바닥 십자선 모습 · 아래 상태 칸.
    /// 그림: controller_meta.png = 시안의 그림에서 지시선을 지운 것(820 × 800) · align_cross.jpg = 11-25 실습 녹화의 한 장면(918 × 616 · 측정 중 장면이다).
    /// </summary>
    private void BuildAlign(Transform pg)
    {
        const float ImgY = 0.036f, CapY = -0.05f;
        Q(pg, "컨트롤러 바탕", -0.285f, ImgY, 0.16f, 0.15f, CBox, 11);
        Img(pg, "RomLine/Overview/controller_meta", -0.285f, ImgY, 0.15f, 0.14f, 820f / 800f);
        T(pg, "메타 로고 — 길게 누르기", 0.1f, CYellow, -0.285f, CapY, 0.18f, TextAlignmentOptions.Center, view.FontBold);
        Q(pg, "십자선 바탕", 0.275f, ImgY, 0.2f, 0.15f, CBox, 11);
        Img(pg, "RomLine/Overview/align_cross", 0.275f, ImgY, 0.195f, 0.14f, 918f / 616f);
        T(pg, "바닥 화살표 = 환자 시선 방향", 0.1f, CYellow, 0.275f, CapY, 0.2f, TextAlignmentOptions.Center, view.FontBold);

        const float L = -0.185f, TW = 0.36f;   // 가운데 글 — 왼쪽 맞춤
        T(pg, "환자와 마주 보고 위치를 맞춥니다", 0.185f, CTx, L + TW * 0.5f, 0.098f, TW, TextAlignmentOptions.Left, view.FontBold);
        string[] line =
        {
            "1. 환자 정면에 서서 환자를 바라봅니다",
            "2. 그대로 <color=#FFF233>메타 로고</color>를 길게 누릅니다",
            "3. 바닥 화살표(환자 시선 방향)가",
            "    내 쪽을 향하면 맞습니다",
        };
        for (int i = 0; i < line.Length; i++)
            T(pg, line[i], 0.14f, CTx, L + TW * 0.5f, 0.058f - i * 0.027f, TW, TextAlignmentOptions.Left, view.FontMedium);

        aBoxEdge = Q(pg, "상태 테두리", 0f, -0.103f, 0.74f, 0.05f, CBlue, 11);
        aBoxFill = Q(pg, "상태 칸", 0f, -0.103f, 0.736f, 0.046f, CBox, 12);
        aMain = T(pg, "", 0.16f, CTx, 0f, -0.095f, 0.72f, TextAlignmentOptions.Center, view.FontBold, 15);
        aSub = T(pg, "", 0.1f, CTx2, 0f, -0.116f, 0.72f, TextAlignmentOptions.Center, view.FontMedium, 15);
    }

    /// <summary>자세정렬 한 쪽(실습에만) — 세 칸: 바른 자세 그림 · 이름 · 문구. 확인은 트리거 한 번 · 음성 없음.</summary>
    private void BuildPosture(Transform pg)
    {
        for (int k = 0; k < 3; k++)
        {
            float x = (k - 1) * 0.25f;
            Q(pg, "그림 바탕 " + k, x, 0.046f, 0.235f, 0.15f, CBox, 11);
            pImage[k] = Img(pg, null, x, 0.046f, 0.145f, 0.145f);
            T(pg, PostureHead[k], 0.15f, CBlue, x, -0.046f, 0.235f, TextAlignmentOptions.Center, view.FontBold);
            var t = T(pg, PostureText[k], 0.11f, CTx, x, -0.092f, 0.225f, TextAlignmentOptions.Top, view.FontMedium);
            t.textWrappingMode = TextWrappingModes.Normal;
            t.rectTransform.sizeDelta = new Vector2(0.225f, 0.06f);
        }
    }

    /// <summary>개요를 띄운다 / 내린다.</summary>
    public void SetVisible(bool on)
    {
        if (root == null) return;
        if (root.gameObject.activeSelf != on) root.gameObject.SetActive(on);
        if (!on) shownKind = -1;
    }

    /// <summary>
    /// 상태가 바뀔 때만 부른다. kind = 지금 쪽의 종류 · step / steps = 몇 번째 쪽 / 모두 몇 쪽(바닥 동그라미) ·
    /// aligned = 위치정렬 쪽에서 메타 로고 길게 신호를 받았다 · noBase = 평가인데 그 사용자의 실습 기록이 없다 ·
    /// exitAsk = 나가기 확인 창 · warn = 아래 주황 알림(없으면 "").
    /// </summary>
    public void Render(int kind, int step, int steps, bool aligned, bool noBase, bool exitAsk, string warn, bool askYes)
    {
        if (root == null) return;
        for (int k = 0; k < KindCount; k++)
            if (pageRoot[k].gameObject.activeSelf != (k == kind)) pageRoot[k].gameObject.SetActive(k == kind);

        numText.text = (step + 1).ToString();
        titleText.text = KindName[kind];
        subText.text = KindSub[kind];
        float tw = titleText.GetPreferredValues(KindName[kind]).x;
        SetLeft(subText, -0.352f + tw + 0.012f, 0.152f, 0.2f);

        var sb = new System.Text.StringBuilder(96);   // 상태가 바뀔 때만 — 매 프레임 아님
        for (int i = 0; i < steps; i++)
            sb.Append(i < step ? "<color=#73E68C>●</color>" : i == step ? "<color=#F2F3F5>●</color>" : "○").Append(' ');
        bool last = step == steps - 1;
        sb.Append("   ").Append(kind == KindAlign ? (aligned ? "<color=#73E68C>곧 넘어갑니다</color>" : "<color=#FFF233>[∞] : 화면 위치 맞춤</color>")   // ★12-01 «[버튼명]» 표기 · ∞ = 메타 로고(RomLineView.MetaGlyph가 스프라이트로 바꾼다 — 글꼴에 ∞가 없다)
                                 : last ? "<color=#FFF233>[트리거] : 확인</color>"
                                 : "<color=#FFF233>[트리거] : 다음 페이지</color>");
        footMid.text = RomLineView.Iconize(sb.ToString());

        if (kind == KindEval && noBaseBack.gameObject.activeSelf != noBase)
        {
            noBaseBack.gameObject.SetActive(noBase);
            noBaseText.gameObject.SetActive(noBase);
        }
        if (kind == KindAlign)
        {
            aBoxEdge.GetComponent<Renderer>().material.color = aligned ? CGreen : CBlue;
            aBoxFill.GetComponent<Renderer>().material.color = aligned ? CGreenBox : CBox;
            aMain.text = aligned ? "위치를 맞췄습니다" : "환자를 바라본 채로 메타 로고를 길게 누르세요";
            aMain.color = aligned ? CGreen : CTx;
            aSub.text = aligned ? "곧 다음으로 넘어갑니다" : "화면과 바닥 화살표가 지금 바라보는 쪽으로 옮겨집니다";
        }
        if (kind == KindPosture) LoadFrames();

        bool w = !string.IsNullOrEmpty(warn);
        if (warnBack.gameObject.activeSelf != w) { warnBack.gameObject.SetActive(w); warnText.gameObject.SetActive(w); }
        if (w)
        {
            warnText.text = warn;
            float ww = warnText.GetPreferredValues(warn).x + 0.03f;
            SetCenterX(warnBack, 0f, ww);
        }
        if (askRoot.gameObject.activeSelf != exitAsk) askRoot.gameObject.SetActive(exitAsk);
        if (exitAsk) askButtons.text = askYes ? "취소     <color=#FFF233>[ 확인 ]</color>" : "<color=#FFF233>[ 취소 ]</color>     확인";

        if (kind != shownKind) shownFrame = -1;   // 그림을 처음부터
        shownKind = kind;
    }

    /// <summary>매 프레임 — 자세정렬 쪽 셋째 그림(어깨 고정)의 프레임만 넘긴다(할당 없음). since = 그 쪽에 들어온 때.</summary>
    public void Tick(float now, float since)
    {
        if (!Visible || shownKind != KindPosture || loop == null) return;
        int f = Mathf.Max(0, (int)((now - since) * Fps)) % loop.Length;
        if (f == shownFrame) return;
        shownFrame = f;
        if (loop[f] != null) pImage[2].mainTexture = loop[f];
    }

    private void LoadFrames()
    {
        if (framesLoaded) return;
        framesLoaded = true;
        int missing = 0;
        for (int k = 0; k < 2; k++)
        {
            var still = Resources.Load<Texture2D>($"RomLine/Overview/posture{k + 1}/a{StillFrame:00}");
            if (still == null) missing++; else pImage[k].mainTexture = still;
        }
        loop = new Texture2D[LoopCount];
        for (int i = 0; i < LoopCount; i++) if ((loop[i] = Resources.Load<Texture2D>($"RomLine/Overview/posture3/a{i:00}")) == null) missing++;
        if (loop[0] != null) pImage[2].mainTexture = loop[0];
        if (missing > 0) Debug.LogWarning($"[선실측] ★개요 — 자세정렬 그림 {missing}장을 못 읽었다(Resources/RomLine/Overview/posture1~3)");
        else Debug.Log($"[선실측] 개요 — 자세정렬 그림 읽음(정지 2장 · 반복 {LoopCount}장)");
    }

    // ── 도우미 ──
    private Transform Q(Transform parent, string name, float x, float y, float w, float h, Color c, int order)
        => view.Quad(parent, name, new Vector2(x, y), new Vector2(w, h), c, order);

    private TextMeshPro T(Transform parent, string text, float size, Color c, float cx, float cy, float width, TextAlignmentOptions align, TMP_FontAsset face, int order = 13)
    {
        var t = view.MakeText(parent, text, size, align, order, face);
        t.color = c;
        // 11-24 조작 아이콘(사용자 «적용» · 시안 V0.6) — 개요 글도 컨트롤러UI와 같은 스프라이트를 쓴다. 에셋이 없으면 글 그대로.
        var icons = RomLineView.ControlIcons();
        if (icons != null) t.spriteAsset = icons;
        t.text = RomLineView.Iconize(text);
        t.rectTransform.sizeDelta = new Vector2(width, size * 0.2f);
        t.transform.localPosition = new Vector3(cx, cy, -0.001f * order);
        return t;
    }

    private Material Img(Transform parent, string path, float x, float y, float boxW, float boxH, float srcAspect = 0f)
    {
        Texture2D tex = path != null ? Resources.Load<Texture2D>(path) : null;
        float w = boxW, h = boxH;
        if (tex != null)
        {
            float aspect = srcAspect > 0f ? srcAspect : tex.width / (float)tex.height;   // 11-24: 가져오기에서 크기가 바뀐 그림은 원본 비율을 넘긴다
            if (boxW / boxH > aspect) w = boxH * aspect; else h = boxW / aspect;
        }
        else if (path != null) Debug.LogWarning($"[선실측] ★개요 — 그림을 못 읽었다: Resources/{path}");
        var q = Q(parent, "그림", x, y, w, h, Color.white, 12);
        Material m = q.GetComponent<Renderer>().material;
        if (tex != null) m.mainTexture = tex;
        return m;
    }

    private static void SetLeft(TextMeshPro t, float left, float y, float width)
    {
        t.rectTransform.sizeDelta = new Vector2(width, t.rectTransform.sizeDelta.y);
        Vector3 p = t.transform.localPosition;
        t.transform.localPosition = new Vector3(left + width * 0.5f, y, p.z);
    }

    private static void SetCenterX(Transform t, float x, float width)
    {
        Vector3 p = t.localPosition;
        t.localPosition = new Vector3(x, p.y, p.z);
        if (width > 0f) t.localScale = new Vector3(width, t.localScale.y, t.localScale.z);
    }

    private static Color Hex(int rgb) => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
}
