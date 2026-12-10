using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 버튼을 클릭하면 대상 플레이어의 UseSkill을 호출한다. (턴 확인·입력 차단 확인은 Player가 한다)
/// 버튼 On Click()에 Player.UseSkill을 직접 연결하는 방식으로 바뀌어 지금은 쓰지 않는다. (씬에서 꺼져 있음)
/// 버튼 오브젝트에 붙이고, 인스펙터에서 대상 플레이어와 트리거 이름을 지정한다.
/// </summary>
[RequireComponent(typeof(Button))]
public class AnimationTriggerButton : MonoBehaviour
{
    [Tooltip("스킬을 사용할 플레이어 (예: Knight)")]
    [SerializeField] private Player target;

    [Tooltip("사용할 스킬의 Trigger 이름 (예: Attack01)")]
    [SerializeField] private string triggerName;

    private Button button;

    private void Awake()
    {
        button = GetComponent<Button>();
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
        if (target == null)
        {
            Debug.LogWarning($"[{name}] 대상 플레이어가 지정되지 않았습니다.", this);
            return;
        }

        target.UseSkill(triggerName);
    }
}
