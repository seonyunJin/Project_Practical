using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 기사 캐릭터. Player를 상속해 체력·피해·사망·버튼 스킬 기능을 그대로 가진다.
/// 기사의 스킬(공격 최대 10개, 비공격 최대 10개)을 여기서 정의한다. 증강 메커니즘은 이후 설계한다.
///
/// 방어 (비공격 스킬, 트리거 "Block")
///  - 방어 중이 아니면: 보호막을 얻고 Blocking = true, Block 트리거로 방어 자세(BlockIdle)에 들어간다.
///  - 이미 방어 중이면: 보호막을 새로 적용하고, Animator에 BlockAgain 트리거가 있으면 추가 동작을 재생한다.
///    추가 동작이 BlockIdle로 돌아올 때까지 턴이 넘어가지 않는다. 트리거가 없으면 바로 턴이 넘어간다.
///  - 보호막은 피해를 먼저 막고, 적 턴이 끝날 때 남아 있으면 0이 된다. (TurnManager에 턴 종료 확인 요청)
///  - 공격 스킬을 쓰면 Blocking = false로 방어 자세가 풀린다.
///
/// Animator에 필요한 파라미터 (Knight 전용)
///  - Block (Trigger): basic → BlockIdle
///  - Blocking (Bool): 방어 자세 유지. false가 되면 BlockIdle → basic
///  - BlockAgain (Trigger, 선택): BlockIdle → 추가 동작 상태. 추가 동작은 Exit Time으로 BlockIdle에 돌아와야 한다.
///    (Block 트리거를 다시 쓰지 않는 이유: BlockIdle에서 Block으로 나가는 전환이 없어 트리거가 남기 때문)
/// </summary>
public class Knight : Player
{
    private const string BlockingParamName = "Blocking";
    private const string BlockAgainTriggerName = "BlockAgain";

    [Header("스킬")]
    [Tooltip("공격 스킬 (최대 10개)")]
    [SerializeField] private List<Skill> attackSkills = new List<Skill>
    {
        new Skill("Attack01", AttackType.Slash),      // Slash 버튼
        new Skill("Attack02", AttackType.Pierce),     // Pierce 버튼
        new Skill("Attack03", AttackType.HugeAttack), // Whirlwind 버튼
    };

    [Tooltip("방어 스킬 (비공격, 방어 버튼)")]
    [SerializeField] private Skill blockSkill = Skill.NonAttack("Block");

    [Header("방어")]
    [Tooltip("방어할 때마다 얻는 보호막 수치. 피해를 먼저 막고, 적 턴이 끝날 때 남아 있으면 0이 된다")]
    [Min(0)]
    [SerializeField] private int shieldAmount = 10;

    /// <summary>현재 보호막</summary>
    public int Shield { get; private set; }

    /// <summary>방어 자세인지 (Animator의 Blocking 값)</summary>
    public bool IsBlocking => Animator != null && Animator.GetBool(BlockingParamName);

    public override IReadOnlyList<Skill> Skills
    {
        get
        {
            List<Skill> skills = new List<Skill>(attackSkills);
            skills.Add(blockSkill);
            return skills;
        }
    }

    protected override bool OnSkillAffect(Skill skill)
    {
        // 공격 스킬: 방어 자세 해제
        if (skill.isAttack)
        {
            if (IsBlocking)
            {
                Animator.SetBool(BlockingParamName, false);
                Debug.Log($"[Knight] '{name}'가 공격해서 방어 자세가 풀립니다.", this);
            }
            return true;
        }

        // 방어 스킬
        if (skill == blockSkill)
        {
            ApplyShield();

            if (IsBlocking)
            {
                // Block 트리거는 보내지 않는다. 추가 동작이 있으면 OnBlockAgain이 BlockAgain 트리거로 직접 재생한다.
                OnBlockAgain();
                return false;
            }

            Animator.SetBool(BlockingParamName, true);
            return true;
        }

        return true;
    }

    /// <summary>
    /// 이미 방어 중에 방어 스킬을 쓸 때 호출된다. (보호막은 호출 전에 이미 새로 적용됨)
    /// Animator에 BlockAgain 트리거가 있으면 추가 동작을 재생한다. PlaySkill이 TurnManager에 시작을 알리고
    /// BlockIdle(Tag Idle)로 돌아올 때까지 감시하므로, 그동안 턴이 넘어가지 않는다.
    /// 트리거가 없으면 아무것도 재생하지 않고 바로 턴이 넘어간다.
    /// </summary>
    private void OnBlockAgain()
    {
        if (!HasTrigger(BlockAgainTriggerName))
        {
            Debug.Log($"[Knight] '{name}'는 이미 방어 중입니다. '{BlockAgainTriggerName}' 트리거가 없어 추가 동작 없이 보호막만 새로 적용합니다.", this);
            return;
        }

        Debug.Log($"[Knight] '{name}'는 이미 방어 중이라 추가 동작 '{BlockAgainTriggerName}'를 재생합니다.", this);
        PlaySkill(BlockAgainTriggerName);
    }

    /// <summary>보호막을 새로 적용하고(더하지 않음), 적 턴이 끝날 때 초기화하도록 TurnManager에 요청한다.</summary>
    private void ApplyShield()
    {
        Shield = shieldAmount;
        Debug.Log($"[Knight] '{name}'가 보호막 {Shield}을 얻었습니다.", this);
        TurnManager.RequestTurnEndCheck(TurnManager.TurnState.EnemyTurn, ResetShield);
    }

    /// <summary>적 턴이 끝날 때 남은 보호막을 0으로 만든다.</summary>
    private void ResetShield()
    {
        if (Shield > 0)
        {
            Debug.Log($"[Knight] 적 턴이 끝나 '{name}'의 남은 보호막 {Shield}이 사라집니다.", this);
        }
        Shield = 0;
    }

    /// <summary>보호막이 피해를 먼저 막는다. 막고 남은 피해량을 돌려준다.</summary>
    protected override int AbsorbDamage(int damage)
    {
        if (Shield <= 0 || damage <= 0)
        {
            return damage;
        }

        int absorbed = Mathf.Min(Shield, damage);
        Shield -= absorbed;
        Debug.Log($"[Knight] '{name}'의 보호막이 피해 {absorbed}을 막았습니다. (남은 보호막 {Shield})", this);
        return damage - absorbed;
    }
}
