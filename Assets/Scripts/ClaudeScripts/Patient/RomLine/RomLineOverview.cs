using TMPro;
using UnityEngine;

/// <summary>
/// ★XR-ROM 측정 전 개요(2026-11-23 사용자 지시 · 시안 D:/CoCoChuna_XR-ROM_측정전개요_시안_V0.5_20261123).
/// 벽면UI 판(<see cref="RomLineView.Panel"/>) 위에 불투명 판을 덮어 5쪽을 그린다 — 1 조작법 · 2 포인팅 위치 · 3~5 자세정렬 ①②③.
///   · 자세 쪽 그림 = Blender로 미리 렌더한 c9 프레임(Resources/RomLine/Overview/posture{1..3}/b·a{00}) — 체크 전(b) · 체크 후(a).
///     ①② = 체크 전 정지 1장 · 체크하면 a00→a14 한 번(12fps) 재생 후 마지막 장에 머문다. ③ = b · a 각각 24장 반복(12fps).
///   · 입력 · 상태(쪽 · 체크 · 나가기)는 <see cref="RomLineSession"/>이 갖고, 여기는 그리기만 한다(Render = 상태가 바뀔 때만 · Tick = 프레임 넘기기만).
/// ★Build는 <see cref="RomLineOcclusion.ApplyToWall"/> <b>앞</b>에 불러야 판 · 그림도 폐색 셰이더를 받는다(텍스처는 _MainTex 그대로).
/// ★Update 할당 금지(VR) — Tick은 텍스처 하나 바꾸기만 한다. 프레임 텍스처는 그 쪽을 처음 볼 때 한 번 읽는다.
/// </summary>
public class RomLineOverview
{
    public const int Pages = 5, PosturePages = 3;
    private const float Fps = 12f;

    private static readonly string[] PageTitle = { "조작법", "포인팅 위치", "자세정렬", "자세정렬", "자세정렬" };
    private static readonly string[] PageSub = { "", "동작마다 두 점", "허리", "가슴 · 어깨", "어깨 고정" };
    /// <summary>자세정렬 문구 — 경추ROM측정.csv «자세정렬» 세 줄 그대로(나레이션 자세점검1~3과 같은 글).</summary>
    public static readonly string[] PostureText =
    {
        "환자를 의자에 편하게 앉히고, 허리를 곧게 펴도록 안내해 주세요.",
        "가슴을 자연스럽게 펴고, 어깨의 힘은 편안히 빼도록 해 주세요.",
        "검사하는 동안 어깨가 따라 돌아가지 않도록 미리 일러 주세요.",
    };
    private static readonly string[] ChipBefore = { "체크 전 — 등이 굽은 자세", "체크 전 — 가슴이 움츠리고 어깨가 솟음", "틀린 예 — 어깨 · 몸통까지 따라 돈다" };
    private static readonly string[] ChipAfter = { "바른 자세 — 허리를 곧게", "바른 자세 — 가슴 펴고 어깨 내림", "바른 예 — 어깨는 그대로, 머리만 돈다" };
    private static readonly int[] BeforeCount = { 1, 1, 24 };
    private static readonly int[] AfterCount = { 15, 15, 24 };
    private static readonly bool[] Loops = { false, false, true };

    // 색 — 실습 개요 규격(PracticeOverviewPanel)과 같다
    private static readonly Color CPanel = Hex(0x1F2023), CBox = Hex(0x2A2B2F), CBox3 = Hex(0x34363B), CNavy = Hex(0x2B3D54);
    private static readonly Color CTx = Hex(0xF2F3F5), CTx2 = Hex(0xA9B0BA), CTx3 = Hex(0x6E7580), CBlue = Hex(0x5AA2FF), CYellow = Hex(0xFFF233);
    private static readonly Color CGreen = Hex(0x73E68C), CGreenBox = Hex(0x1E3A28), CRedBox = Hex(0x4A1F22), CWarn = Hex(0xFFB547), CExitBox = Hex(0x6B1F1F);

    private RomLineView view;
    private Transform root;
    private Transform[] pageRoot = new Transform[Pages];
    private TextMeshPro numText, titleText, subText, pillText, footLeft, footMid, exitText, startText, warnText, hintText, askButtons;
    private Transform pillBack, exitBack, startBack, warnBack, askRoot;
    private readonly Transform[] bars = new Transform[3];
    // 자세 쪽(3장)
    private readonly TextMeshPro[] pIndex = new TextMeshPro[3], pBig = new TextMeshPro[3], pCheckMain = new TextMeshPro[3], pCheckSub = new TextMeshPro[3], pChip = new TextMeshPro[3];
    private readonly Transform[] pBoxEdge = new Transform[3], pBoxFill = new Transform[3], pSquare = new Transform[3], pChipBack = new Transform[3];
    private readonly Material[] pImage = new Material[3];
    private Texture2D[][] before = new Texture2D[3][], after = new Texture2D[3][];
    private int shownFrame = -1, shownPage = -1;
    private bool shownChecked;

    /// <summary>체크 그림(체크 후) 한 바퀴의 길이(초) — 11-24 체크 뒤 저절로 넘어가기의 기준(①② 15장 · ③ 24장 / 12fps).</summary>
    public static float CheckAnimSeconds(int k) => AfterCount[k] / Fps;

    public bool Built => root != null;
    public bool Visible => root != null && root.gameObject.activeSelf;

    public void Build(RomLineView v, Transform panel)
    {
        view = v;
        root = new GameObject("측정 전 개요").transform;
        root.SetParent(panel, false);
        float W = RomLineView.PanelW, H = RomLineView.PanelH;
        Q(root, "바탕", 0f, 0f, W, H, CPanel, 10);

        // 머리 — 쪽 번호 원 · 제목 · 부제 · 잠금 알약
        Q(root, "번호", -0.372f, 0.158f, 0.026f, 0.026f, CNavy, 11);
        numText = T(root, "1", 0.15f, CBlue, -0.372f, 0.158f, 0.03f, TextAlignmentOptions.Center, view.FontBold);
        titleText = T(root, "", 0.27f, CTx, -0.352f + 0.09f, 0.158f, 0.18f, TextAlignmentOptions.Left, view.FontBold);
        subText = T(root, "", 0.11f, CTx2, -0.20f + 0.1f, 0.152f, 0.2f, TextAlignmentOptions.Left, view.FontMedium);
        pillBack = Q(root, "알약", 0.30f, 0.158f, 0.15f, 0.024f, CBox, 11);
        pillText = T(root, "", 0.105f, CTx2, 0.30f, 0.158f, 0.17f, TextAlignmentOptions.Center, view.FontMedium);
        Q(root, "구분선", 0f, 0.135f, 0.75f, 0.0012f, CBox3, 11);

        // 쪽
        for (int p = 0; p < Pages; p++)
        {
            pageRoot[p] = new GameObject("쪽 " + (p + 1)).transform;
            pageRoot[p].SetParent(root, false);
        }
        BuildControls(pageRoot[0]);
        BuildPoints(pageRoot[1]);
        for (int k = 0; k < PosturePages; k++) BuildPosture(pageRoot[2 + k], k);

        // 바닥 — 체크 진행 · 쪽 표시 · 측정 시작 · 나가기
        footLeft = T(root, "", 0.105f, CTx2, -0.375f + 0.06f, -0.166f, 0.12f, TextAlignmentOptions.Left, view.FontMedium);
        for (int i = 0; i < 3; i++) bars[i] = Q(root, "진행 " + i, -0.235f + i * 0.022f, -0.166f, 0.018f, 0.004f, CBox3, 11);
        footMid = T(root, "", 0.13f, CTx2, 0f, -0.166f, 0.4f, TextAlignmentOptions.Center, view.FontMedium);   // 11-25: 0.105 → 0.13(트리거 안내가 눈에 띄게)
        startBack = Q(root, "측정 시작", 0.235f, -0.166f, 0.115f, 0.024f, CBox, 11);
        startText = T(root, "트리거 : 측정 시작", 0.11f, CTx3, 0.235f, -0.166f, 0.115f, TextAlignmentOptions.Center, view.FontBold);
        exitBack = Q(root, "나가기", 0.34f, -0.166f, 0.07f, 0.024f, CBox, 11);
        exitText = T(root, "▼ : 나가기", 0.11f, CTx2, 0.34f, -0.166f, 0.07f, TextAlignmentOptions.Center, view.FontMedium);
        hintText = T(root, "", 0.105f, CTx3, -0.375f + 0.1f, -0.137f, 0.2f, TextAlignmentOptions.Left, view.FontMedium);

        // 알림(2초) · 나가기 확인
        warnBack = Q(root, "알림", 0f, -0.137f, 0.17f, 0.026f, new Color(0.35f, 0.22f, 0.05f, 1f), 15);
        warnText = T(root, "", 0.13f, CWarn, 0f, -0.137f, 0.2f, TextAlignmentOptions.Center, view.FontBold, 16);
        askRoot = new GameObject("나가기 확인").transform;
        askRoot.SetParent(root, false);
        Q(askRoot, "테두리", 0f, 0f, 0.204f, 0.084f, new Color(1f, 0.55f, 0.55f, 1f), 16);
        Q(askRoot, "바탕", 0f, 0f, 0.2f, 0.08f, CExitBox, 17);
        T(askRoot, "정말 나갈까요?", 0.2f, CTx, 0f, 0.018f, 0.2f, TextAlignmentOptions.Center, view.FontBold, 18);
        // 11-24 확인 창 한 가지 방식 — [취소] [확인] · 기본 취소 · ◀▶ 고르기 · 트리거 실행
        askButtons = T(askRoot, "", 0.14f, CTx, 0f, -0.008f, 0.2f, TextAlignmentOptions.Center, view.FontBold, 18);
        T(askRoot, "◀▶ : 고르기 · 트리거 : 실행", 0.1f, CTx2, 0f, -0.03f, 0.2f, TextAlignmentOptions.Center, view.FontMedium, 18);

        root.gameObject.SetActive(false);
    }

    private void BuildControls(Transform pg)
    {
        // ★11-25 사용자 지시 «두 사진 거리 좀 띄워 · 양옆에 하나씩 크게 · 버튼 명칭은 기능으로(측정값 초기화) · 부연 설명은 문장으로 · 그립 설명은 빼»:
        //   그림을 둘로 잘랐다(controller_face 457 × 605 · controller_side 360 × 275 — controller.png에서 자르고 그립 지시선을 지운 것) ·
        //   왼쪽 = 버튼면(1.14배) · 오른쪽 = 옆모습(1.6배) · 가운데는 버튼면 오른쪽 설명 자리. 지시선 · 점은 그림에, 글은 여기서 얹는다.
        //   ★조작 이름은 컨트롤러UI 안내(RomLineSession)와 같은 말로 — 측정값 초기화 · 되돌리기 · 탭 이동 · 선택 · 화면 위치 맞춤 · 점 찍기.
        const float FaceH = 0.25f, FaceMpp = FaceH / 605f, FaceW = 457f * FaceMpp;   // 버튼면 1px = m
        const float FaceL = -0.215f, FaceT = 0.122f;
        Img(pg, "RomLine/Overview/controller_face", FaceL + FaceW * 0.5f, FaceT - FaceH * 0.5f, FaceW, FaceH, 457f / 605f);
        const float SideW = 0.21f, SideMpp = SideW / 360f, SideH = 275f * SideMpp;   // 옆모습 1px = m
        const float SideL = 0.165f, SideT = 0.045f;
        Img(pg, "RomLine/Overview/controller_side", SideL + SideW * 0.5f, SideT - SideH * 0.5f, SideW, SideH, 360f / 275f);
        // (그림 px x, y = 지시선 끝) · 정렬 · 이름 · 설명
        Label(pg, FaceL + 450f * FaceMpp, FaceT - 50f * FaceMpp, 'l', "스틱 · 이동 · 선택", "◀▶ 좌우로 밀어 상단 탭 이동\n▲▼ 위아래로 밀어 메뉴 항목 선택");   // ★11-25 사용자 전달 «조작키 - 기능 : 조작방법 / 상세»를 참조해 다듬은 글(제목 = 키 · 기능 · 아래 = 어떻게 누르면 무엇이 되나)
        Label(pg, FaceL + 450f * FaceMpp, FaceT - 192f * FaceMpp, 'l', "메타 로고 · 화면 위치 맞춤", "원하는 쪽을 바라보고 길게 누르면\n화면이 바라보는 쪽으로 옮겨짐");
        Label(pg, FaceL + 8f * FaceMpp, FaceT - 150f * FaceMpp, 'r', "B · 측정값 초기화", "1초간 길게 누르면 현재 탭의\n측정값을 지우고 다시 측정");
        Label(pg, FaceL + 8f * FaceMpp, FaceT - 258f * FaceMpp, 'R', "A · 되돌리기", "누를 때마다 직전에 찍은\n점 · 측정선을 하나씩 취소");
        Label(pg, SideL + 40f * SideMpp, SideT - 267f * SideMpp, 'c', "트리거 · 점 찍기 · 실행", "당겨서 측정할 점 찍기\n메뉴에서는 선택한 항목 실행");
        T(pg, "오른쪽 컨트롤러 · 버튼면", 0.085f, CTx3, FaceL + FaceW * 0.5f, FaceT - FaceH - 0.01f, 0.15f, TextAlignmentOptions.Center, view.FontMedium);
        T(pg, "안쪽 옆모습", 0.085f, CTx3, SideL + SideW * 0.62f, SideT + 0.008f, 0.15f, TextAlignmentOptions.Center, view.FontMedium);
    }

    /// <summary>
    /// 조작법 그림의 버튼 설명 — (x, y) = 지시선 끝. 'l' 오른쪽으로 · 'r' 왼쪽으로(이름은 선 위 · 설명은 선 아래) ·
    /// 'R' 왼쪽으로 · 이름 · 설명 모두 선 아래(위 설명과 겹치지 않게) · 'c' 선 아래 가운데. 설명은 여러 줄(\n)을 받는다 — 윗줄 기준으로 내려 쓴다.
    /// </summary>
    private void Label(Transform pg, float x, float y, char align, string name, string desc)
    {
        const float W = 0.2f, Gap = 0.004f, NameSize = 0.15f, DescSize = 0.105f, DescBox = 0.04f;
        Color cDesc = new Color(0.66f, 0.78f, 0.91f, 1f);
        float cx, nameY;
        TextAlignmentOptions an, ad;
        if (align == 'c') { cx = x; nameY = y - 0.012f; an = TextAlignmentOptions.Center; ad = TextAlignmentOptions.Top; }
        else
        {
            bool left = align == 'l';
            cx = left ? x + Gap + W * 0.5f : x - Gap - W * 0.5f;
            nameY = align == 'R' ? y - 0.011f : y + 0.0105f;
            an = left ? TextAlignmentOptions.Left : TextAlignmentOptions.Right;
            ad = left ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.TopRight;
        }
        T(pg, name, NameSize, CTx, cx, nameY, W, an, view.FontBold);
        float descTop = nameY - 0.0115f;   // 이름 아래
        var d = T(pg, desc, DescSize, cDesc, cx, descTop - DescBox * 0.5f, W, ad, view.FontMedium);
        d.rectTransform.sizeDelta = new Vector2(W, DescBox);
    }

    private void BuildPoints(Transform pg)
    {
        Q(pg, "그림 바탕", -0.1575f, -0.0075f, 0.435f, 0.255f, CBox, 11);
        Img(pg, "RomLine/Overview/points", -0.1575f, -0.0075f, 0.425f, 0.25f);
        string[] head = { "굴곡 · 신전 · 우측굴 · 좌측굴", "우회전", "좌회전" };
        string[] line = { "<color=#FFF233>미간점</color> → <color=#FFF233>턱끝점</color>",
                          "<color=#FFF233>미간점</color> → <color=#29B6FF>왼쪽 이주점</color>",
                          "<color=#FFF233>미간점</color> → <color=#29B6FF>오른쪽 이주점</color>" };
        float x = 0.225f, w = 0.3f;
        for (int i = 0; i < 3; i++)
        {
            float cy = 0.093f - i * 0.055f;
            Q(pg, "칸 " + i, x, cy, w, 0.048f, CBox, 11);
            T(pg, head[i], 0.12f, CTx, x - w * 0.5f + 0.01f + 0.14f, cy + 0.01f, 0.28f, TextAlignmentOptions.Left, view.FontBold);
            T(pg, line[i], 0.12f, CTx, x - w * 0.5f + 0.01f + 0.14f, cy - 0.011f, 0.28f, TextAlignmentOptions.Left, view.FontMedium);
        }
        Q(pg, "세 번", x, -0.1f, w, 0.06f, CBox, 11);
        T(pg, "같은 두 점을 세 번 찍는다 — 자세마다 직선 하나", 0.11f, CTx, x - w * 0.5f + 0.01f + 0.14f, -0.087f, 0.28f, TextAlignmentOptions.Left, view.FontBold);
        T(pg, "<color=#EBEBEB>——</color> 중립   <color=#FF6B05>——</color> 능동   <color=#F2994D>——</color> 압박", 0.12f, CTx, x - w * 0.5f + 0.01f + 0.14f, -0.112f, 0.28f, TextAlignmentOptions.Left, view.FontMedium);   // 선 = — (━ U+2501은 KoPub · 대체 글꼴 둘 다 없다 · 11-23 실측)
    }

    private void BuildPosture(Transform pg, int k)
    {
        pIndex[k] = T(pg, $"자세정렬 {k + 1}/3", 0.1f, CBlue, -0.375f + 0.09f, 0.112f, 0.18f, TextAlignmentOptions.Left, view.FontBold);
        pBig[k] = T(pg, PostureText[k], 0.21f, CTx, -0.375f + 0.18f, 0.068f, 0.36f, TextAlignmentOptions.Left, view.FontBold);
        pBig[k].textWrappingMode = TextWrappingModes.Normal;
        pBig[k].rectTransform.sizeDelta = new Vector2(0.36f, 0.07f);
        pBoxEdge[k] = Q(pg, "체크 테두리", -0.195f, -0.02f, 0.362f, 0.054f, CBlue, 11);
        pBoxFill[k] = Q(pg, "체크 칸", -0.195f, -0.02f, 0.358f, 0.05f, CBox, 12);
        Q(pg, "네모 테두리", -0.355f, -0.02f, 0.026f, 0.026f, CTx3, 13);
        pSquare[k] = Q(pg, "네모", -0.355f, -0.02f, 0.022f, 0.022f, CBox, 14);
        pCheckMain[k] = T(pg, "", 0.15f, CTx, -0.33f + 0.1f, -0.012f, 0.2f, TextAlignmentOptions.Left, view.FontBold, 15);
        pCheckSub[k] = T(pg, "", 0.095f, CTx2, -0.33f + 0.1f, -0.031f, 0.2f, TextAlignmentOptions.Left, view.FontMedium, 15);

        Q(pg, "그림 바탕", 0.1975f, -0.0075f, 0.355f, 0.255f, CBox, 11);
        pImage[k] = Img(pg, null, 0.1975f, -0.0075f, 0.25f, 0.25f);
        pChipBack[k] = Q(pg, "상태 칩", 0.1f, 0.103f, 0.15f, 0.02f, CRedBox, 13);
        pChip[k] = T(pg, "", 0.095f, CTx, 0.1f, 0.103f, 0.3f, TextAlignmentOptions.Center, view.FontBold, 14);
    }

    /// <summary>개요를 띄운다 / 내린다.</summary>
    public void SetVisible(bool on)
    {
        if (root == null) return;
        if (root.gameObject.activeSelf != on) root.gameObject.SetActive(on);
        if (!on) shownPage = -1;
    }

    /// <summary>
    /// 상태가 바뀔 때만 부른다. page 0~4 · check = 자세 셋의 체크 · checkTime = 체크한 때(전환 재생 시작) ·
    /// exitCursor = ▼ 나가기를 골랐다 · exitAsk = 나가기 확인 안내 · warn = 아래 주황 알림(없으면 "").
    /// </summary>
    public void Render(int page, bool[] check, bool exitCursor, bool exitAsk, string warn, bool narrating, bool askYes)
    {
        if (root == null) return;
        for (int p = 0; p < Pages; p++)
            if (pageRoot[p].gameObject.activeSelf != (p == page)) pageRoot[p].gameObject.SetActive(p == page);

        int done = (check[0] ? 1 : 0) + (check[1] ? 1 : 0) + (check[2] ? 1 : 0);
        bool all = done == 3;
        numText.text = (page + 1).ToString();
        titleText.text = PageTitle[page];
        subText.text = PageSub[page];
        float tw = titleText.GetPreferredValues(PageTitle[page]).x;
        SetLeft(subText, -0.352f + tw + 0.012f, 0.152f, 0.2f);
        pillText.text = all ? "준비 완료 — 메뉴로 넘어갑니다" : "측정 전 확인 — 조작 잠금";   // 11-24: 마지막 체크 뒤 저절로 시작
        pillText.color = all ? CGreen : CTx2;
        float pw = pillText.GetPreferredValues(pillText.text).x + 0.02f;
        SetCenterX(pillBack, 0.375f - pw * 0.5f, pw);
        SetCenterX(pillText.transform, 0.375f - pw * 0.5f, -1f);
        pillBack.GetComponent<Renderer>().material.color = all ? CGreenBox : CBox;

        // ★11-24 사용자 지시: 바닥 왼쪽 «자세정렬 체크 n/3» · 막대 삭제 · 가운데는 동그라미만 · 나가기 삭제
        footLeft.text = "";
        for (int i = 0; i < 3; i++) if (bars[i].gameObject.activeSelf) bars[i].gameObject.SetActive(false);
        if (exitBack.gameObject.activeSelf) { exitBack.gameObject.SetActive(false); exitText.gameObject.SetActive(false); }
        var sb = new System.Text.StringBuilder(96);   // 상태가 바뀔 때만 — 매 프레임 아님
        for (int p = 0; p < Pages; p++)
        {
            bool cur = p == page, ok = p >= 2 && check[p - 2];
            sb.Append(cur ? "<color=#F2F3F5>●</color>" : ok ? "<color=#73E68C>●</color>" : "○").Append(' ');
        }
        // ★11-25 사용자 «페이지 넘기는 조작 설명을 없앴더니 눈에 잘 안 보인다 — 동그라미 있는 곳에 트리거로 넘기는 안내»:
        //   동그라미 옆에 지금 트리거가 하는 일을 노랗게 — 1 · 2쪽 «다음 페이지» · 자세 쪽 «체크»(음성 중 · 체크 뒤에는 저절로 넘어가므로 그 말로).
        bool posture = page >= 2, chk = posture && check[page - 2];
        sb.Append("   ").Append(!posture ? "<color=#FFF233>트리거 : 다음 페이지</color>"
                                 : chk ? "<color=#73E68C>곧 넘어갑니다</color>"
                                 : narrating ? "안내 음성이 끝나면 트리거 : 체크"
                                 : "<color=#FFF233>트리거 : 체크</color>");
        footMid.text = RomLineView.Iconize(sb.ToString());   // 11-24 «트리거 : » → 아이콘(상태가 바뀔 때만)

        bool last = page == Pages - 1;
        // 11-24: «트리거 : 측정 시작» 버튼은 없앴다 — 마지막 체크 뒤 저절로 시작한다
        if (startBack.gameObject.activeSelf) { startBack.gameObject.SetActive(false); startText.gameObject.SetActive(false); }

        // 자세 쪽
        if (page >= 2)
        {
            int k = page - 2;
            bool c = check[k];
            bool wait = !c && narrating;   // 11-24: 나레이션이 끝나야 체크를 받는다
            pBoxEdge[k].GetComponent<Renderer>().material.color = c ? CGreen : exitCursor || wait ? CBox3 : CBlue;
            pBoxFill[k].GetComponent<Renderer>().material.color = c ? CGreenBox : CBox;
            pSquare[k].GetComponent<Renderer>().material.color = c ? CGreen : CBox;
            pCheckMain[k].text = c ? "체크했습니다" : wait ? "안내 음성을 듣는 중" : RomLineView.Iconize("트리거 : 체크");
            pCheckSub[k].text = c ? (last ? "곧 메뉴로 넘어갑니다" : "곧 다음 쪽으로 넘어갑니다")
                              : wait ? "음성이 끝나면 체크할 수 있습니다" : "환자에게 안내한 뒤 체크";
            pChip[k].text = c ? ChipAfter[k] : ChipBefore[k];
            float cw = pChip[k].GetPreferredValues(pChip[k].text).x + 0.016f;
            float cx = 0.1975f - 0.355f * 0.5f + 0.008f + cw * 0.5f;
            SetCenterX(pChipBack[k], cx, cw);
            SetCenterX(pChip[k].transform, cx, -1f);
            pChipBack[k].GetComponent<Renderer>().material.color = c ? CGreenBox : CRedBox;
            pChip[k].color = c ? CGreen : new Color(1f, 0.55f, 0.55f, 1f);
            hintText.text = "";   // 11-24: 체크 칸 한 곳에서만 안내한다(«▶ : 다음 페이지» 없앰)
            LoadFrames(k);
        }
        else hintText.text = "";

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

        if (page != shownPage || (page >= 2 && check[page - 2] != shownChecked)) shownFrame = -1;   // 그림을 처음부터
        shownPage = page;
        shownChecked = page >= 2 && check[page - 2];
    }

    /// <summary>매 프레임 — 자세 쪽 그림의 프레임만 넘긴다(할당 없음). since = 지금 상태(체크 · 해제 · 쪽 들어옴)가 시작된 때.</summary>
    public void Tick(float now, float since)
    {
        if (!Visible || shownPage < 2) return;
        int k = shownPage - 2;
        Texture2D[] seq = shownChecked ? after[k] : before[k];
        if (seq == null || seq.Length == 0) return;
        int f = Mathf.Max(0, (int)((now - since) * Fps));
        f = (shownChecked ? Loops[k] : true) ? f % seq.Length : Mathf.Min(f, seq.Length - 1);
        if (f == shownFrame) return;
        shownFrame = f;
        if (seq[f] != null) pImage[k].mainTexture = seq[f];
    }

    private void LoadFrames(int k)
    {
        if (before[k] != null) return;
        before[k] = new Texture2D[BeforeCount[k]];
        after[k] = new Texture2D[AfterCount[k]];
        int missing = 0;
        for (int i = 0; i < BeforeCount[k]; i++) if ((before[k][i] = Resources.Load<Texture2D>($"RomLine/Overview/posture{k + 1}/b{i:00}")) == null) missing++;
        for (int i = 0; i < AfterCount[k]; i++) if ((after[k][i] = Resources.Load<Texture2D>($"RomLine/Overview/posture{k + 1}/a{i:00}")) == null) missing++;
        if (missing > 0) Debug.LogWarning($"[선실측] ★개요 — 자세 {k + 1} 그림 {missing}장을 못 읽었다(Resources/RomLine/Overview/posture{k + 1})");
        else Debug.Log($"[선실측] 개요 — 자세 {k + 1} 그림 읽음(체크 전 {BeforeCount[k]} · 체크 후 {AfterCount[k]}장)");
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
