using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 버튼을 클릭하면 TurnManager에 플레이어 동작을 요청한다.
/// 플레이어 턴일 때만 대상 Animator에 트리거가 전달되고, 애니메이션이 끝나면 턴이 넘어간다.
/// UIManager가 입력을 막고 있으면(턴 알림 표시 중 등) 요청하지 않는다.
/// 버튼 오브젝트에 붙이고, 인스펙터에서 TurnManager, UIManager, 대상, 트리거 이름을 지정한다.
/// </summary>
[RequireComponent(typeof(Button))]
public class AnimationTriggerButton : MonoBehaviour
{
    [Tooltip("씬의 TurnManager")]
    [SerializeField] private TurnManager turnManager;

    [Tooltip("씬의 UIManager (입력 차단 확인용)")]
    [SerializeField] private UIManager uiManager;

    [Tooltip("애니메이션을 실행할 대상의 Animator (예: Knight)")]
    [SerializeField] private Animator target;

    [Tooltip("대상 Animator Controller에 있는 Trigger 파라미터 이름 (예: Attack 01)")]
    [SerializeField] private string triggerName;

    private Button button;

    private void Awake()
    {
        button = GetComponent<Button>();

        if (uiManager == null)
        {
            Debug.LogWarning($"[{name}] UIManager가 지정되지 않아 입력 차단(턴 알림 표시 중 등)을 확인할 수 없습니다. 인스펙터에서 UI Manager를 연결하세요.", this);
        }
    }

    private void OnEnable()
    {
        button.onClick.AddListener(OnClick);
    }

    private void OnDisable()
    {
        button.onClick.RemoveListener(OnClick);
    }

    private void OnClick()
    {
        if (turnManager == null)
        {
            Debug.LogWarning($"[{name}] TurnManager가 지정되지 않았습니다.", this);
            return;
        }

        if (uiManager != null && uiManager.IsInputBlocked)
        {
            Debug.Log($"[{name}] 입력이 막혀 있는 상태(턴 알림 표시 중 등)라서 입력을 무시했습니다.", this);
            return;
        }

        turnManager.TryPlayerAction(target, triggerName);
    }
}
