using TMPro;
using UnityEngine;

/// <summary>
/// 캐릭터 머리 위에 보호막 수치를 표시한다. 캐릭터 자식의 월드 스페이스 캔버스(예: Knight/ShieldCanvas)에 붙인다.
/// 1. 표시할 캐릭터는 인스펙터로 연결하지 않고, 부모에서 Character를 찾는다. (UI가 캐릭터와 한 몸이므로
///    캐릭터를 프리팹으로 만들거나 캐릭터 선택으로 생성해도 연결이 끊기지 않는다)
/// 2. 시작(Start) 시 캐릭터의 ShieldChanged 이벤트를 구독하고 한 번 직접 갱신한다.
///    이후에는 총 보호막 숫자가 실제로 바뀔 때만 갱신한다. 매 프레임 확인하지 않는다.
/// 3. 보호막이 0보다 크면 shieldRoot(방패 아이콘 + 숫자)를 켜고 숫자를 표시한다. 0이면 shieldRoot를 숨긴다.
/// 4. 파괴될 때(OnDestroy) 구독을 해제한다.
/// 카메라 방향은 에디터에서 캔버스 회전으로 한 번 맞춘다. (코드로 돌리지 않는다)
/// 주의: 이 컴포넌트는 shieldRoot 안이 아니라 그 바깥(캔버스)에 붙인다. 꺼진 오브젝트의 스크립트는 다시 켤 수 없다.
/// </summary>
public class ShieldUI : MonoBehaviour
{
    [Tooltip("보호막이 있을 때만 켜는 오브젝트 (방패 아이콘과 숫자 텍스트의 부모). 이 컴포넌트가 붙은 오브젝트가 아니어야 한다")]
    [SerializeField] private GameObject shieldRoot;

    [Tooltip("보호막 수치를 표시할 TextMeshPro 텍스트 (숫자만)")]
    [SerializeField] private TMP_Text shieldText;

    /// <summary>부모에서 찾은 표시 대상. 없으면 null.</summary>
    private Character target;

    private void Start()
    {
        if (shieldRoot == null)
        {
            Debug.LogWarning($"[ShieldUI] '{name}'에 shieldRoot가 연결되지 않아 보호막이 0일 때 숨길 수 없습니다.", this);
        }
        else if (shieldRoot == gameObject)
        {
            Debug.LogWarning($"[ShieldUI] '{name}': shieldRoot가 이 컴포넌트가 붙은 오브젝트입니다. 숨긴 뒤 다시 켤 수 없으니 자식 오브젝트를 연결하세요.", this);
        }

        if (shieldText == null)
        {
            Debug.LogWarning($"[ShieldUI] '{name}'에 보호막 텍스트(shieldText)가 연결되지 않아 수치를 표시하지 못합니다.", this);
        }

        target = GetComponentInParent<Character>();
        if (target == null)
        {
            Debug.LogWarning($"[ShieldUI] '{name}'의 부모에 Character가 없어 보호막을 표시하지 못합니다.", this);
            return;
        }

        target.ShieldChanged += OnShieldChanged;
        OnShieldChanged(target);
    }

    private void OnDestroy()
    {
        if (target != null)
        {
            target.ShieldChanged -= OnShieldChanged;
        }
    }

    /// <summary>캐릭터의 총 보호막이 바뀌면 호출된다. 0보다 크면 표시하고, 0이면 숨긴다.</summary>
    private void OnShieldChanged(Character character)
    {
        int shield = character.Shield;
        bool hasShield = shield > 0;

        if (shieldRoot != null && shieldRoot != gameObject)
        {
            shieldRoot.SetActive(hasShield);
        }

        if (shieldText != null && hasShield)
        {
            shieldText.text = shield.ToString();
        }
    }
}
