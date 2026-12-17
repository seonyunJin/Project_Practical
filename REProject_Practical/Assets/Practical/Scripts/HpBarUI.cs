using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 캐릭터 한 명의 체력을 바와 숫자로 표시한다. 체력바 오브젝트(예: Canvas/PlayerHPBar)에 붙인다.
/// 0. 표시할 캐릭터는 직접 연결하지 않고, 시작(Start) 시 BattleManager에게 물어본다. (side: 플레이어 또는 적)
///    BattleManager가 캐릭터를 정하는 방식이 바뀌어도(캐릭터 선택 등) 체력바는 고칠 필요가 없다.
/// 1. 시작(Start) 시 대상 캐릭터의 HpChanged 이벤트를 구독하고, 한 번 직접 갱신한다.
///    (구독 전에 들어간 체력, 예: 전투 시작 시 진행 데이터 체력도 표시하기 위함)
/// 2. 이후에는 대상의 체력 숫자가 실제로 바뀔 때(HpChanged)만 갱신한다. 매 프레임 확인하지 않는다.
/// 3. 바: 채움 이미지(Image Type = Filled)의 fillAmount = 현재 체력 / 최대 체력
///    숫자: "현재 체력 / 최대 체력" (예: 80 / 100)
///    사망으로 체력이 음수가 되면 바와 숫자 모두 0으로 표시한다. (실제 체력 값은 바꾸지 않는다)
/// 4. 파괴될 때(OnDestroy) 구독을 해제한다.
/// </summary>
public class HpBarUI : MonoBehaviour
{
    /// <summary>체력을 표시할 쪽</summary>
    public enum Side
    {
        Player, // BattleManager.Player
        Enemy,  // BattleManager.Enemy
    }

    [Tooltip("씬의 BattleManager (표시할 캐릭터를 물어본다)")]
    [SerializeField] private BattleManager battleManager;

    [Tooltip("체력을 표시할 쪽 (예: PlayerHPBar → Player, EnemyHPBar → Enemy)")]
    [SerializeField] private Side side = Side.Player;

    [Tooltip("체력 비율만큼 채워지는 이미지. Image Type = Filled, Fill Method = Horizontal로 설정한다")]
    [SerializeField] private Image fill;

    [Tooltip("체력 숫자를 표시할 TextMeshPro 텍스트 (\"현재 체력 / 최대 체력\"). 비워 두면 숫자는 표시하지 않는다")]
    [SerializeField] private TMP_Text hpText;

    /// <summary>BattleManager에게 물어 정한 표시 대상. 없으면 null.</summary>
    private Character target;

    private void Start()
    {
        if (battleManager == null)
        {
            Debug.LogWarning($"[HpBarUI] '{name}'에 BattleManager가 연결되지 않아 표시할 캐릭터를 알 수 없습니다.", this);
            return;
        }

        target = side == Side.Player ? battleManager.Player : battleManager.Enemy;
        if (target == null)
        {
            Debug.LogWarning($"[HpBarUI] '{name}': BattleManager에 {side} 캐릭터가 없어 체력을 표시하지 못합니다.", this);
            return;
        }

        if (fill == null)
        {
            Debug.LogWarning($"[HpBarUI] '{name}'에 채움 이미지(fill)가 연결되지 않아 체력 바를 표시하지 못합니다.", this);
        }
        else if (fill.type != Image.Type.Filled)
        {
            Debug.LogWarning($"[HpBarUI] '{name}'의 채움 이미지 '{fill.name}'의 Image Type이 Filled가 아니라 바가 줄어들지 않습니다.", fill);
        }

        target.HpChanged += OnHpChanged;
        OnHpChanged(target);
    }

    private void OnDestroy()
    {
        if (target != null)
        {
            target.HpChanged -= OnHpChanged;
        }
    }

    /// <summary>대상의 체력이 바뀌면 호출된다. 바와 숫자를 갱신한다.</summary>
    private void OnHpChanged(Character character)
    {
        int currentHp = Mathf.Max(0, character.CurrentHp);
        int maxHp = character.MaxHp;

        if (fill != null)
        {
            fill.fillAmount = (float)currentHp / maxHp;
        }

        if (hpText != null)
        {
            hpText.text = $"{currentHp} / {maxHp}";
        }
    }
}
