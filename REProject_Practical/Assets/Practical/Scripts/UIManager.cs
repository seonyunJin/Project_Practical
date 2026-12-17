using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 화면 UI를 관리한다.
/// - 턴 알림: 턴이 시작되면 턴 알림 메시지를 일정 시간 띄운다.
/// - 입력 차단: 막혀 있는 동안 플레이어 입력(버튼)을 받지 않는다. 턴 알림이 떠 있는 동안 막힌다.
/// - 플레이어 버튼: 버튼을 누를 수 없을 때는 투명도를 낮추고 클릭을 막는다. (투명도는 인스펙터에서 설정)
/// - 전투 결과: 전투 시작 시 게임 오버 UI와 증강 선택 UI(EnhanceUI)를 끄고,
///   BattleManager의 Defeat를 받으면 게임 오버 UI, Win을 받으면 AugmentManager에 증강 배정을 요청하고 EnhanceUI를 켠다.
///   배정된 증강이 0개면 EnhanceUI를 건너뛰고 대기 시간 뒤 씬을 다시 불러온다.
/// - 증강 선택 후: EnhanceUI를 끄고, 대기 시간 뒤 씬을 다시 불러온다. (테스트용, 스테이지 선택창 대신)
/// - 증강 아이콘: 가진 증강을 처음 선택한 순서대로 아이콘 칸(0번 = 가장 오른쪽)에 하나씩 표시한다.
///   같은 증강은 한 칸만 쓰고, 스택이 2 이상이면 칸 자식의 TextMeshPro 텍스트에 스택 수(숫자만)를 표시한다.
///   증강이 없는 칸은 끈다. 전투 시작 시와 증강을 선택했을 때 갱신한다.
/// - 스테이지: BattleManager의 StageChanged를 받아 스테이지 텍스트에 "Stage 현재 스테이지 / 최종 스테이지"(예: Stage 3 / 10)를 표시한다.
/// 씬에 하나 두고(예: Canvas 또는 빈 오브젝트), 인스펙터에서 연결한다.
/// </summary>
public class UIManager : MonoBehaviour
{
    [Tooltip("씬의 TurnManager")]
    [SerializeField] private TurnManager turnManager;

    [Tooltip("씬의 BattleManager (승리·패배 알림을 받는다)")]
    [SerializeField] private BattleManager battleManager;

    [Header("전투 결과")]
    [Tooltip("패배하면 켜는 게임 오버 UI (예: Canvas/GameOver)")]
    [SerializeField] private GameObject gameOverUI;

    [Tooltip("승리하면 켜는 증강 선택 UI")]
    [SerializeField] private GameObject enhanceUI;

    [Tooltip("씬의 AugmentManager (승리 시 증강 배정을 요청하고, 증강 선택 알림을 받는다)")]
    [SerializeField] private AugmentManager augmentManager;

    [Tooltip("증강을 선택해 EnhanceUI를 끈 뒤 씬을 다시 불러오기까지 기다리는 시간(초). (테스트용, 스테이지 선택창 대신)")]
    [Min(0f)]
    [SerializeField] private float reloadDelayAfterAugment = 2f;

    [Header("증강 아이콘")]
    [Tooltip("가진 증강을 표시하는 아이콘 칸 (예: Canvas/EnhanceIcons의 자식 Image들). 채우는 순서대로 넣는다 (0번 = 가장 오른쪽 칸). " +
             "칸마다 자식으로 스택 수를 표시할 TextMeshPro 텍스트를 하나 둔다")]
    [SerializeField] private List<Image> augmentIconSlots = new List<Image>();

    [Header("스테이지")]
    [Tooltip("\"현재 스테이지 / 최종 스테이지\"를 표시할 TextMeshPro 텍스트 (예: Canvas/RoundUI). 전투 시작 시 BattleManager의 StageChanged를 받아 갱신한다")]
    [SerializeField] private TMP_Text stageText;

    [Header("턴 알림")]
    [Tooltip("턴 알림 패널 (예: Canvas/TurnMessagePanel). 배경 이미지와 텍스트(자식)를 묶은 오브젝트로, 통째로 켜고 끈다")]
    [SerializeField] private GameObject turnMessagePanel;

    [SerializeField] private string playerTurnMessage = "Player Turn";
    [SerializeField] private Color playerTurnColor = Color.white;

    [SerializeField] private string enemyTurnMessage = "Enemy Turn";
    [SerializeField] private Color enemyTurnColor = Color.red;

    [Tooltip("턴 알림을 띄워 두는 시간(초). 이 시간 동안 플레이어 입력이 막힌다")]
    [SerializeField] private float turnMessageDuration = 1.5f;

    [Header("플레이어 버튼")]
    [Tooltip("플레이어 행동 버튼들의 부모 (예: Canvas/Buttons). 버튼을 누를 수 없을 때는 투명도를 낮추고 클릭을 막는다")]
    [SerializeField] private GameObject playerButtons;

    [Tooltip("버튼을 누를 수 있을 때의 투명도 (1 = 불투명)")]
    [Range(0f, 1f)]
    [SerializeField] private float buttonsEnabledAlpha = 1f;

    [Tooltip("버튼을 누를 수 없을 때의 투명도 (0 = 완전히 투명)")]
    [Range(0f, 1f)]
    [SerializeField] private float buttonsDisabledAlpha = 0.3f;

    // 버튼 부모의 CanvasGroup. 자식 버튼 전체의 투명도와 클릭 가능 여부를 한 번에 바꾼다.
    private CanvasGroup playerButtonsGroup;
    private bool? buttonsCanClick;

    // 입력을 막고 있는 요청 수. 0보다 크면 입력을 받지 않는다.
    private int inputBlockCount;

    // 패널 자식에서 찾아온 알림 텍스트
    private TMP_Text turnMessageText;

    private Coroutine turnMessageRoutine;
    private bool turnMessageBlocksInput;

    /// <summary>플레이어 입력이 막혀 있는지</summary>
    public bool IsInputBlocked => inputBlockCount > 0;

    /// <summary>턴 알림이 떠 있는지 (적 턴에 TurnManager가 알림이 끝날 때까지 적 행동을 미룰 때 쓴다)</summary>
    public bool IsShowingTurnMessage => turnMessagePanel != null && turnMessagePanel.activeSelf;

    /// <summary>플레이어 입력을 막는다. 반드시 UnblockInput과 짝을 맞춰 호출한다.</summary>
    public void BlockInput()
    {
        inputBlockCount++;
    }

    /// <summary>BlockInput으로 막은 입력을 푼다.</summary>
    public void UnblockInput()
    {
        inputBlockCount = Mathf.Max(0, inputBlockCount - 1);
    }

    private void Awake()
    {
        SetupPlayerButtons();
        HideBattleResultUI();

        if (turnMessagePanel == null)
        {
            return;
        }

        // 패널을 끄면 UIManager도 같이 꺼지므로, UIManager는 패널 바깥에 두어야 한다.
        if (transform.IsChildOf(turnMessagePanel.transform))
        {
            Debug.LogWarning($"[{name}] UIManager가 턴 알림 패널 안에 있습니다. 패널을 끌 때 UIManager도 꺼지므로 패널 바깥 오브젝트로 옮기세요.", this);
        }

        turnMessageText = turnMessagePanel.GetComponentInChildren<TMP_Text>(true);
        if (turnMessageText == null)
        {
            Debug.LogWarning($"[{name}] 턴 알림 패널 안에서 TextMeshPro 텍스트를 찾지 못했습니다.", turnMessagePanel);
        }

        turnMessagePanel.SetActive(false);
    }

    private void Start()
    {
        // 씬을 다시 불러와도 지금까지 얻은 증강을 표시한다. (ProgressManager는 Awake에서 준비된다)
        RefreshAugmentIcons();
    }

    /// <summary>
    /// 진행 데이터의 증강을 처음 선택한 순서대로 아이콘 칸에 표시한다. (0번 칸 = 가장 오른쪽)
    /// 스택이 2 이상이면 칸 자식 텍스트에 스택 수를 표시하고, 1이면 텍스트를 끈다. 증강이 없는 칸은 끈다.
    /// </summary>
    private void RefreshAugmentIcons()
    {
        ProgressManager progress = ProgressManager.Instance;
        List<OwnedAugment> owned = progress != null ? progress.Data.augments : new List<OwnedAugment>();

        if (progress == null)
        {
            Debug.LogWarning($"[{name}] 씬에 ProgressManager가 없어 증강 아이콘을 표시할 수 없습니다.", this);
        }

        if (owned.Count > augmentIconSlots.Count)
        {
            Debug.LogWarning($"[{name}] 가진 증강({owned.Count}개)이 아이콘 칸({augmentIconSlots.Count}개)보다 많아 " +
                             $"{owned.Count - augmentIconSlots.Count}개는 표시하지 않습니다.", this);
        }

        for (int i = 0; i < augmentIconSlots.Count; i++)
        {
            Image slot = augmentIconSlots[i];
            if (slot == null)
            {
                Debug.LogWarning($"[{name}] 증강 아이콘 칸 {i}번이 비어 있습니다.", this);
                continue;
            }

            Augment augment = i < owned.Count ? progress.FindAugment(owned[i].id) : null;
            if (augment == null)
            {
                slot.gameObject.SetActive(false);
                continue;
            }

            slot.gameObject.SetActive(true);
            slot.sprite = augment.Icon;
            if (augment.Icon == null)
            {
                Debug.LogWarning($"[{name}] 증강 '{augment.Description}'(id {augment.Id})에 아이콘이 없어 빈 이미지로 표시합니다.", augment);
            }

            ShowAugmentStack(slot, owned[i].stack);
        }
    }

    /// <summary>칸 자식 텍스트에 스택 수를 표시한다. 스택이 1 이하면 텍스트를 끈다.</summary>
    private void ShowAugmentStack(Image slot, int stack)
    {
        TMP_Text stackText = slot.GetComponentInChildren<TMP_Text>(true);
        if (stackText == null)
        {
            if (stack > 1)
            {
                Debug.LogWarning($"[{name}] 증강 아이콘 칸 '{slot.name}'에 TextMeshPro 텍스트가 없어 스택 수({stack})를 표시하지 못했습니다.", slot);
            }
            return;
        }

        bool show = stack > 1;
        stackText.gameObject.SetActive(show);
        if (show)
        {
            stackText.text = stack.ToString();
        }
    }

    private void SetupPlayerButtons()
    {
        if (playerButtons == null)
        {
            Debug.LogWarning($"[{name}] Player Buttons가 지정되지 않아 버튼 투명도 조절을 하지 않습니다.", this);
            return;
        }

        // 버튼 부모에 CanvasGroup이 없으면 자동으로 붙인다.
        if (!playerButtons.TryGetComponent(out playerButtonsGroup))
        {
            playerButtonsGroup = playerButtons.AddComponent<CanvasGroup>();
        }

        // 게임 시작 직후(턴 시작 전)에는 누를 수 없는 상태로 시작한다.
        ApplyButtonsState(false);
    }

    /// <summary>
    /// 버튼을 누를 수 있을 때(플레이어 턴 + 입력 차단 없음)는 불투명하게, 아니면 투명도를 낮추고 클릭을 막는다.
    /// 턴 상태와 입력 차단은 여러 곳에서 바뀌므로 매 프레임 확인하고, 달라졌을 때만 바꾼다.
    /// </summary>
    private void Update()
    {
        if (playerButtonsGroup == null)
        {
            return;
        }

        bool canClick = turnManager != null
            && turnManager.State == TurnManager.TurnState.PlayerTurn
            && !IsInputBlocked;

        if (buttonsCanClick != canClick)
        {
            ApplyButtonsState(canClick);
        }
    }

    private void ApplyButtonsState(bool canClick)
    {
        buttonsCanClick = canClick;
        playerButtonsGroup.alpha = canClick ? buttonsEnabledAlpha : buttonsDisabledAlpha;
        playerButtonsGroup.interactable = canClick;   // 버튼 클릭·하이라이트 막기
        playerButtonsGroup.blocksRaycasts = canClick; // 클릭이 버튼에 닿지 않게
    }

#if UNITY_EDITOR
    // 플레이 중 인스펙터에서 투명도를 바꾸면 바로 반영한다.
    private void OnValidate()
    {
        if (playerButtonsGroup != null && buttonsCanClick.HasValue)
        {
            ApplyButtonsState(buttonsCanClick.Value);
        }
    }
#endif

    /// <summary>전투 시작 시 게임 오버 UI와 EnhanceUI를 끈다.</summary>
    private void HideBattleResultUI()
    {
        if (gameOverUI != null)
        {
            gameOverUI.SetActive(false);
        }
        else
        {
            Debug.LogWarning($"[{name}] Game Over UI가 지정되지 않아 패배해도 게임 오버 화면을 띄울 수 없습니다.", this);
        }

        if (enhanceUI != null)
        {
            enhanceUI.SetActive(false);
        }
        else
        {
            Debug.LogWarning($"[{name}] Enhance UI가 지정되지 않아 승리해도 증강 선택 화면을 띄울 수 없습니다.", this);
        }
    }

    private void OnEnable()
    {
        if (turnManager == null)
        {
            Debug.LogWarning($"[{name}] TurnManager가 지정되지 않았습니다.", this);
        }
        else
        {
            turnManager.TurnStarted += OnTurnStarted;
        }

        if (battleManager == null)
        {
            Debug.LogWarning($"[{name}] BattleManager가 지정되지 않아 승리·패배 화면을 띄울 수 없습니다.", this);
        }
        else
        {
            battleManager.Win += OnWin;
            battleManager.Defeat += OnDefeat;
            battleManager.StageChanged += OnStageChanged;
        }

        if (augmentManager == null)
        {
            Debug.LogWarning($"[{name}] AugmentManager가 지정되지 않아 증강을 배정하거나 증강 선택 후 처리를 할 수 없습니다.", this);
        }
        else
        {
            augmentManager.AugmentSelected += OnAugmentSelected;
        }
    }

    private void OnDisable()
    {
        if (turnManager != null)
        {
            turnManager.TurnStarted -= OnTurnStarted;
        }

        if (battleManager != null)
        {
            battleManager.Win -= OnWin;
            battleManager.Defeat -= OnDefeat;
            battleManager.StageChanged -= OnStageChanged;
        }

        if (augmentManager != null)
        {
            augmentManager.AugmentSelected -= OnAugmentSelected;
        }
        HideTurnMessage();
    }

    /// <summary>스테이지가 정해지면: 스테이지 텍스트에 "Stage 현재 스테이지 / 최종 스테이지"를 표시한다.</summary>
    private void OnStageChanged()
    {
        if (stageText == null)
        {
            Debug.LogWarning($"[{name}] 스테이지 텍스트(stageText)가 연결되지 않아 스테이지를 표시하지 못했습니다.", this);
            return;
        }

        stageText.text = $"Stage {battleManager.Stage} / {battleManager.FinalStage}";
    }

    /// <summary>
    /// 승리: 증강을 버튼에 배정하고 EnhanceUI를 켠다.
    /// 배정된 증강이 0개면(고를 증강이 없음) EnhanceUI를 켜지 않고, 대기 시간 뒤 씬을 다시 불러온다.
    /// </summary>
    private void OnWin()
    {
        if (augmentManager != null && augmentManager.PrepareChoices() == 0)
        {
            Debug.Log($"[{name}] 고를 수 있는 증강이 없어 증강 선택 화면을 건너뜁니다.", this);
            StartCoroutine(ReloadSceneAfterDelay());
            return;
        }

        if (enhanceUI != null)
        {
            enhanceUI.SetActive(true);
            Debug.Log($"[{name}] 승리해서 증강 선택 화면(EnhanceUI)을 띄웁니다.", this);
        }
    }

    /// <summary>증강 선택: EnhanceUI를 끄고, 증강 아이콘을 갱신한 뒤, 대기 시간 뒤 씬을 다시 불러온다.</summary>
    private void OnAugmentSelected(Augment augment)
    {
        if (enhanceUI != null)
        {
            enhanceUI.SetActive(false);
        }
        RefreshAugmentIcons();
        StartCoroutine(ReloadSceneAfterDelay());
    }

    /// <summary>테스트용: 스테이지 선택창 대신 현재 씬을 다시 불러온다. (진행 데이터는 ProgressManager가 이어 간다)</summary>
    private IEnumerator ReloadSceneAfterDelay()
    {
        Debug.Log($"[{name}] {reloadDelayAfterAugment}초 뒤 씬을 다시 불러옵니다. (테스트용, 스테이지 선택창 대신)", this);
        yield return new WaitForSeconds(reloadDelayAfterAugment);

        Scene scene = SceneManager.GetActiveScene();
        SceneManager.LoadScene(scene.buildIndex);
    }

    /// <summary>패배: 게임 오버 UI를 켠다.</summary>
    private void OnDefeat()
    {
        if (gameOverUI != null)
        {
            gameOverUI.SetActive(true);
            Debug.Log($"[{name}] 패배해서 게임 오버 화면을 띄웁니다.", this);
        }
    }

    private void OnTurnStarted(TurnManager.TurnState state)
    {
        switch (state)
        {
            case TurnManager.TurnState.PlayerTurn:
                ShowTurnMessage(playerTurnMessage, playerTurnColor);
                break;
            case TurnManager.TurnState.EnemyTurn:
                ShowTurnMessage(enemyTurnMessage, enemyTurnColor);
                break;
        }
    }

    private void ShowTurnMessage(string message, Color color)
    {
        if (turnMessagePanel == null || turnMessageText == null)
        {
            Debug.LogWarning($"[{name}] 턴 알림 패널 또는 패널 안의 텍스트가 없습니다.", this);
            return;
        }

        // 이전 메시지가 아직 떠 있으면 정리하고 새로 띄운다.
        HideTurnMessage();

        turnMessageText.text = message;
        turnMessageText.color = color;
        turnMessagePanel.SetActive(true);

        BlockInput();
        turnMessageBlocksInput = true;

        turnMessageRoutine = StartCoroutine(HideTurnMessageAfterDelay());
    }

    private IEnumerator HideTurnMessageAfterDelay()
    {
        yield return new WaitForSeconds(turnMessageDuration);
        turnMessageRoutine = null;
        HideTurnMessage();
    }

    private void HideTurnMessage()
    {
        if (turnMessageRoutine != null)
        {
            StopCoroutine(turnMessageRoutine);
            turnMessageRoutine = null;
        }

        if (turnMessagePanel != null)
        {
            turnMessagePanel.SetActive(false);
        }

        if (turnMessageBlocksInput)
        {
            turnMessageBlocksInput = false;
            UnblockInput();
        }
    }
}
