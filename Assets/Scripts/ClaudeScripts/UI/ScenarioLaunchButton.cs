using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 새 로비 메뉴의 시나리오 카드(Toggle) → 기존 브레인(LobbyAuthUI_Complete) 경유 실행 어댑터.
///
/// ★리스킨 원칙: 로그인 체크/로그인 팝업/인덱스 저장/씬 로드 등 실제 동작은 전부
///   LobbyAuthUI_Complete.OnScenarioCardClicked(index)가 담당한다. 이 어댑터는 새 메뉴
///   카드가 Toggle이라 브레인의 Button 자동배선(Card_01~05 탐색)에 안 꽂히는 것을
///   우회해, 토글이 켜지는 순간 그 public 핸들러를 직접 호출만 한다.
///   (이전엔 ScenarioLauncher로 브레인을 우회했으나 종료확인/설문/로그인팝업이 빠져 철회)
///
/// 이 프로젝트의 버튼은 전부 Toggle(모멘터리)이므로 isOn=true 순간 실행하고 곧바로
/// off로 되돌린다. 카테고리 탭과 달리 ToggleGroup엔 넣지 않는다(개별 액션).
///
/// [사용] 동작하는 시나리오 카드에 부착 + scenarioIndex 지정.
///        인덱스는 TrainingScene의 ScenarioBootstrapper.scenarioConfigs[] 순서와 반드시 일치해야 한다.
///        아직 동작하지 않는 플레이스홀더 카드에는 붙이지 않는다.
/// </summary>
[RequireComponent(typeof(Toggle))]
public class ScenarioLaunchButton : MonoBehaviour
{
    [Tooltip("ScenarioBootstrapper.scenarioConfigs[] 위치와 일치해야 하는 시나리오 인덱스(0부터). " +
             "0상부승모근 1견갑거근 2대흉근 3흉쇄유돌근 4사각근 5두개골교정 6두개골PM교정 " +
             "7두개골PJ교정 8복와위_하부흉추_굴곡변위 9앙와위_흉추_신전변위 10제1늑골_앙와위 " +
             "11제2늑골_상방변위 12경추ROM측정(가상환자) 13경추ROM실측(현실모드)\n" +
             "★배열 중간에 시나리오를 삽입하면 뒤쪽 카드의 인덱스가 전부 밀린다. " +
             "삽입 후에는 반드시 lobby.unity의 모든 카드를 재확인할 것 " +
             "(2026-08-01 PJ를 7에 삽입하면서 카드 8~11이 한 칸씩 어긋난 전례).")]
    [SerializeField] private int scenarioIndex;

    // ★2026-09-18 — 실측 기록 프로그램은 TrainingScene이 아니라 <b>별도 씬</b>에서 돈다(패스스루 전용).
    //   인덱스(13)를 코드에 박지 않고 카드가 직접 "이 씬으로 간다"고 들고 있게 했다 —
    //   인덱스는 시나리오를 중간에 넣을 때마다 밀린다(08-01 전례).
    [Tooltip("비우면 종전대로 TrainingScene으로 간다.\n" +
             "이름을 넣으면 그 씬으로 간다(예: RomMarkerScene). ★Build Settings에 들어 있어야 한다.\n" +
             "로그인 확인·인덱스 저장은 종전과 같이 거친다.")]
    [SerializeField] private string sceneOverride = "";

    [Tooltip("비우면 씬에서 자동 검색. 로그인/팝업/씬로드를 담당하는 브레인")]
    [SerializeField] private LobbyAuthUI_Complete lobbyAuthUI;

    private Toggle toggle;

    private void Awake()
    {
        toggle = GetComponent<Toggle>();
        toggle.group = null;               // 액션 버튼은 그룹 미소속(모멘터리)
        toggle.onValueChanged.AddListener(OnChanged);

        if (lobbyAuthUI == null)
        {
            lobbyAuthUI = FindFirstObjectByType<LobbyAuthUI_Complete>();
            if (lobbyAuthUI == null)
                ChunaLogger.LogError($"[ScenarioLaunchButton] LobbyAuthUI_Complete를 찾을 수 없습니다! index={scenarioIndex}");
        }
    }

    private void OnChanged(bool isOn)
    {
        if (!isOn) return;

        // 모멘터리 복구: 로그인 팝업 등으로 씬 전환이 없을 수 있으니 눌린 상태를 즉시 되돌린다.
        toggle.SetIsOnWithoutNotify(false);

        // 2026-10-27: 로그인돼 있고 TrainingScene으로 가는 카드면 모드 팝업(VR/XR × 실습/평가)을 먼저 띄운다.
        //   씬을 따로 지정한 카드(실측 기록 씬 등)는 모드가 의미 없어 종전대로 바로 간다.
        //   팝업이 씬에 없으면 종전대로 — 실습 씬에서 모드를 고른다.
        // ★11-13 사용자 «다른 시나리오 진입처럼 양식 맞출 것» — XR-ROM(선 실측 · sceneOverride RomLineScene)도 실습 / 평가를 고른다.
        //   그래서 씬을 지정한 카드도 팝업을 띄운다(지금 씬 지정 카드는 그 하나뿐 · 옛 RomMarkerScene 카드는 11-13에 RomLineScene으로 바꿨다).
        if (TryShowPopup()) return;

        if (lobbyAuthUI != null)
            lobbyAuthUI.OnScenarioCardClicked(scenarioIndex, sceneOverride);   // 로그인 체크·팝업·인덱스저장·씬로드 = 브레인이 처리
        else
            ChunaLogger.LogError($"[ScenarioLaunchButton] 브레인 참조 없음! index={scenarioIndex}");
    }

    /// <summary>
    /// 로그인돼 있고 모드 팝업이 씬에 있으면 이 카드의 팝업을 연다(못 열면 false). 카드를 눌렀을 때와,
    /// ★11-25 시나리오에서 로비로 돌아왔을 때(<see cref="LobbyReturn"/> · LobbyModePopup이 부른다) 같은 길을 탄다.
    /// 꺼져 있는 카드(다른 탭)는 Awake가 아직 안 돌았을 수 있어 브레인을 여기서도 찾는다.
    /// </summary>
    public bool TryShowPopup()
    {
        if (lobbyAuthUI == null) lobbyAuthUI = FindFirstObjectByType<LobbyAuthUI_Complete>();
        if (lobbyAuthUI == null || !lobbyAuthUI.IsLoggedIn) return false;
        var popup = LobbyModePopup.Instance;
        if (popup == null) return false;
        var card = GetComponent<LobbyItemCard>();
        var photo = transform.Find("Content/Background/사진")?.GetComponent<UnityEngine.UI.Image>();   // 카드 사진 칸(10-27 분리)
        var sub = transform.Find("Content/Background/Elements/Label (1)")?.GetComponent<TMPro.TMP_Text>();   // 카드 부제 = 기법명
        popup.Show(scenarioIndex, card != null ? card.DisplayName : name, lobbyAuthUI, photo != null ? photo.sprite : null, sub != null ? sub.text : null, sceneOverride);
        return true;
    }

    /// <summary>이 카드가 그 진입(인덱스 + 지정 씬)의 카드인가 — 돌아올 때 다시 열 카드를 찾는 데 쓴다(런타임).</summary>
    public bool Matches(int index, string scene) => scenarioIndex == index && (sceneOverride ?? "").Trim() == (scene ?? "").Trim();

#if UNITY_EDITOR
    public int ScenarioIndex => scenarioIndex;
#endif
}
