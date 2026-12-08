using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// 화면 UI를 관리한다.
/// - 턴 알림: 턴이 시작되면 턴 알림 메시지를 일정 시간 띄운다.
/// - 입력 차단: 막혀 있는 동안 플레이어 입력(버튼)을 받지 않는다. 턴 알림이 떠 있는 동안 막힌다.
/// 씬에 하나 두고(예: Canvas 또는 빈 오브젝트), 인스펙터에서 연결한다.
/// </summary>
public class UIManager : MonoBehaviour
{
    [Tooltip("씬의 TurnManager")]
    [SerializeField] private TurnManager turnManager;

    [Header("턴 알림")]
    [Tooltip("턴 알림 패널 (예: Canvas/TurnMessagePanel). 배경 이미지와 텍스트(자식)를 묶은 오브젝트로, 통째로 켜고 끈다")]
    [SerializeField] private GameObject turnMessagePanel;

    [SerializeField] private string playerTurnMessage = "Player Turn";
    [SerializeField] private Color playerTurnColor = Color.white;

    [SerializeField] private string enemyTurnMessage = "Enemy Turn";
    [SerializeField] private Color enemyTurnColor = Color.red;

    [Tooltip("턴 알림을 띄워 두는 시간(초). 이 시간 동안 플레이어 입력이 막힌다")]
    [SerializeField] private float turnMessageDuration = 1.5f;

    // 입력을 막고 있는 요청 수. 0보다 크면 입력을 받지 않는다.
    private int inputBlockCount;

    // 패널 자식에서 찾아온 알림 텍스트
    private TMP_Text turnMessageText;

    private Coroutine turnMessageRoutine;
    private bool turnMessageBlocksInput;

    /// <summary>플레이어 입력이 막혀 있는지</summary>
    public bool IsInputBlocked => inputBlockCount > 0;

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

    private void OnEnable()
    {
        if (turnManager == null)
        {
            Debug.LogWarning($"[{name}] TurnManager가 지정되지 않았습니다.", this);
            return;
        }
        turnManager.TurnStarted += OnTurnStarted;
    }

    private void OnDisable()
    {
        if (turnManager != null)
        {
            turnManager.TurnStarted -= OnTurnStarted;
        }
        HideTurnMessage();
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
