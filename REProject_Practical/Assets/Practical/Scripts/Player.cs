using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 플레이어 캐릭터의 부모 클래스. (Knight 등)
/// 버튼 입력을 받아 TurnManager에 행동을 요청하고, 받아들여지면 스킬 애니메이션을 실행하고 적에게 피해를 준다.
/// 턴 확인, IDLE 확인, 턴 넘기기는 TurnManager가 한다. (애니메이션이 모두 끝나면 턴이 넘어간다)
/// 스킬은 하위 클래스(Knight 등)에서 정의한다. (Character.Skills)
/// 피해량 = 공격력 x 계수 + 기본 피해량
/// 전투 시작 시 BattleManager가 ApplyProgress로 진행 데이터의 능력치와 메커니즘 증강을 넣는다.
/// </summary>
public class Player : Character
{
    [Header("공격")]
    [Tooltip("공격력")]
    [Min(0)]
    [SerializeField] private int attackPower = 10;

    [Header("연결")]
    [Tooltip("씬의 UIManager (입력 차단 확인용)")]
    [SerializeField] private UIManager uiManager;

    [Tooltip("씬의 BattleManager (적 정보를 받아 온다)")]
    [SerializeField] private BattleManager battleManager;

    /// <summary>BattleManager에서 받아 와 저장해 둔 적. 공격할 때마다 사용한다.</summary>
    private Monster enemy;

    /// <summary>
    /// 가진 메커니즘 증강과 그 스택 (증강 → 스택). (능력치 증강은 효과가 이미 진행 데이터 수치에 들어 있으므로 넣지 않는다)
    /// 효과 처리는 캐릭터 클래스가 자기 증강을 찾아 한다. (예: Knight의 반격, 보호막 지속)
    /// </summary>
    private readonly Dictionary<MechanismAugment, int> mechanismAugments = new Dictionary<MechanismAugment, int>();

    public int AttackPower => attackPower;

    /// <summary>가진 메커니즘 증강 (스택 제외)</summary>
    public IEnumerable<MechanismAugment> MechanismAugments => mechanismAugments.Keys;

    /// <summary>이 메커니즘 증강의 스택. 가지고 있지 않으면 0.</summary>
    public int GetAugmentStack(MechanismAugment augment)
    {
        if (augment == null)
        {
            return 0;
        }
        return mechanismAugments.TryGetValue(augment, out int stack) ? stack : 0;
    }

    /// <summary>전투 시작 시 BattleManager가 호출한다. 진행 데이터의 능력치와 메커니즘 증강(증강 → 스택)을 넣는다.</summary>
    public void ApplyProgress(int attackPower, int maxHp, int currentHp, IReadOnlyDictionary<MechanismAugment, int> augments)
    {
        this.attackPower = attackPower;
        ApplyHp(maxHp, currentHp);

        mechanismAugments.Clear();
        foreach (KeyValuePair<MechanismAugment, int> pair in augments)
        {
            mechanismAugments[pair.Key] = pair.Value;
        }
    }

    /// <summary>
    /// 진행 데이터의 최대 체력과 현재 체력을 넣는다. (더하지 않고 덮어쓴다)
    /// 전투 시작 시(ApplyProgress)와 증강 선택 직후(BattleManager)에 호출된다.
    /// </summary>
    public void ApplyHp(int maxHp, int currentHp)
    {
        ChangeHp(maxHp, currentHp);
    }

    protected override void Start()
    {
        base.Start();

        if (uiManager == null)
        {
            Debug.LogWarning($"[Player] '{name}'에 UIManager가 연결되지 않아 입력 차단(턴 알림 표시 중 등)을 확인할 수 없습니다.", this);
        }

        if (battleManager == null)
        {
            Debug.LogWarning($"[Player] '{name}'에 BattleManager가 연결되지 않아 적 정보를 받을 수 없습니다.", this);
        }
        else
        {
            enemy = battleManager.Enemy;
        }
    }

    /// <summary>
    /// 버튼에서 호출한다. (Button > On Click()에 이 함수를 연결하고 트리거 이름을 적는다)
    /// 예: Slash 버튼 → "Attack01", 방어 버튼 → "Block"
    /// 공격 스킬: 피해 예약 → 추가 효과(OnSkillAffect) → 애니메이션
    /// 비공격 스킬: 추가 효과(OnSkillAffect) → 애니메이션 (적에게는 아무 일도 없다)
    /// </summary>
    public void UseSkill(string triggerName)
    {
        if (!CanAcceptInput())
        {
            return;
        }

        Skill skill = FindSkill(triggerName);
        if (skill == null)
        {
            Debug.LogWarning($"[Player] '{name}'에 트리거 '{triggerName}'를 쓰는 스킬이 없습니다.", this);
            return;
        }

        // 애니메이션이 없으면 턴을 쓰지 않도록, 턴 요청 전에 확인한다.
        if (!HasTrigger(triggerName))
        {
            Debug.Log($"[Player] '{name}'에 '{triggerName}' 트리거가 전달되었지만 대응하는 애니메이션이 없어 종료합니다.", this);
            return;
        }

        if (!TurnManager.TryBeginPlayerAction(this))
        {
            return;
        }

        if (skill.isAttack)
        {
            int damage = CalculateDamage(skill);
            Debug.Log($"[Player] '{name}'가 '{triggerName}' 공격 ({skill.attackType}, 피해량 {damage} = 공격력 {attackPower} x {skill.coefficient} + {skill.baseDamage})", this);

            if (enemy == null)
            {
                Debug.LogWarning($"[Player] 공격할 적이 없습니다. BattleManager의 Enemy를 확인하세요.", this);
            }
            else
            {
                // 피해는 타격 프레임(Animation Event HitTiming)에 들어간다.
                WaitHitTiming(enemy, damage, skill.attackType);
            }
        }
        else
        {
            Debug.Log($"[Player] '{name}'가 비공격 스킬 '{triggerName}' 사용", this);
        }

        // 추가 효과를 적용하고, 애니메이션 실행 여부를 받는다.
        if (OnSkillAffect(skill))
        {
            PlaySkill(triggerName);
        }
        else
        {
            // 스킬 트리거를 보내지 않는 경우: 예약된 피해가 있으면 바로 준다. (지금은 공격 스킬에서 false를 돌려주는 경우 없음)
            // OnSkillAffect가 다른 트리거로 추가 동작을 직접 재생했을 수 있으므로(예: Knight의 BlockAgain), "애니메이션 없음"이라고 단정하지 않는다.
            HitTiming();
            Debug.Log($"[Player] '{name}'의 '{triggerName}' 트리거는 보내지 않았습니다.", this);
        }
    }

    /// <summary>
    /// 스킬이 받아들여진 직후 호출된다. 스킬의 추가 효과를 적용한다. (하위 클래스에서 재정의)
    /// 돌려주는 값: true면 스킬 애니메이션(트리거)을 실행하고, false면 애니메이션 없이 넘어간다.
    /// 기본: 추가 효과 없음, 애니메이션 실행.
    /// </summary>
    protected virtual bool OnSkillAffect(Skill skill)
    {
        return true;
    }

    /// <summary>사망, 입력 차단(턴 알림 표시 중 등), TurnManager 연결을 확인한다.</summary>
    private bool CanAcceptInput()
    {
        if (IsDead)
        {
            Debug.Log($"[Player] '{name}'는 사망해서 행동할 수 없습니다.", this);
            return false;
        }

        if (uiManager != null && uiManager.IsInputBlocked)
        {
            Debug.Log("[Player] 입력이 막혀 있는 상태(턴 알림 표시 중 등)라서 입력을 무시했습니다.", this);
            return false;
        }

        if (TurnManager == null)
        {
            Debug.LogWarning($"[Player] '{name}'에 TurnManager가 연결되지 않았습니다.", this);
            return false;
        }

        return true;
    }

    /// <summary>피해량 = 공격력 x 계수 + 기본 피해량 (반올림)</summary>
    public int CalculateDamage(Skill skill)
    {
        return Mathf.RoundToInt(attackPower * skill.coefficient) + skill.baseDamage;
    }
}
