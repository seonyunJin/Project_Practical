using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 기사 캐릭터. Player를 상속해 체력·피해·사망·버튼 스킬 기능을 그대로 가진다.
/// 기사의 스킬(공격 최대 10개, 비공격 최대 10개)을 여기서 정의한다.
/// 기사의 메커니즘 증강은 증강 하나당 MechanismAugment 자식 클래스 하나로 만든다. (스킬 훅은 첫 메커니즘 증강 설계 때 정한다)
///
/// 방어 (비공격 스킬, 트리거 "Block")
///  - 방어 중이 아니면: 보호막을 얻고 Blocking = true, Block 트리거로 방어 자세(BlockIdle)에 들어간다.
///  - 이미 방어 중이면: 보호막을 얻고, Animator에 BlockAgain 트리거가 있으면 추가 동작을 재생한다.
///    추가 동작이 BlockIdle로 돌아올 때까지 턴이 넘어가지 않는다. 트리거가 없으면 바로 턴이 넘어간다.
///  - 보호막은 보호막 어펙트(ShieldAffect)로 건다. 얻을 때마다 기존 보호막과 따로 걸리고(총 보호막은 합),
///    피해를 먼저 막으며(먼저 얻은 보호막부터), 0 이하가 되거나 지속 턴이 끝나면 사라진다. (처리는 Character와 ShieldAffect가 한다)
///  - 지속 턴 = 1 + 보호막 지속 증강(KnightShieldDurationAugment) 스택. 증강이 없으면 1턴(적 턴이 끝나면 사라짐).
///  - 공격 스킬을 쓰면 Blocking = false로 방어 자세가 풀린다. 이미 얻은 보호막은 그대로 남는다.
///
/// 반격 (메커니즘 증강 KnightCounterAugment를 가졌을 때)
///  - 방어 중에 적 공격의 타격 프레임이 오면 피해를 바로 받지 않고(InterceptHit) 반격 판정 UI(CounterUI)를 띄운다.
///    판정 중에는 게임 시간이 멈춘다.
///  - 성공: 피해를 무시하고, 반격 공격 피해를 예약한 뒤 반격 트리거를 보낸다. 방어 자세를 풀고(Blocking = false)
///    적에게는 반격당함 트리거를 감시 없이 보낸다. (적의 공격 감시가 IDLE 복귀까지 이어서 기다린다)
///    반격 트리거를 보내지 못하면 적에게 반격당함을 보내지 않고 일반 피격으로 처리한다.
///  - 실패: 평소처럼 피해를 받는다. (보호막 적용 후 피격)
///
/// Animator에 필요한 파라미터 (Knight 전용)
///  - Block (Trigger): basic → BlockIdle
///  - Blocking (Bool): 방어 자세 유지. false가 되면 BlockIdle → basic
///  - BlockAgain (Trigger, 선택): BlockIdle → 추가 동작 상태. 추가 동작은 Exit Time으로 BlockIdle에 돌아와야 한다.
///    (Block 트리거를 다시 쓰지 않는 이유: BlockIdle에서 Block으로 나가는 전환이 없어 트리거가 남기 때문)
///  - 반격 트리거 (Trigger, 반격 증강의 반격 공격 트리거 이름, 기본 Counter): BlockIdle → 반격 → 반격 공격(Exit Time) → basic.
///    중간 상태에는 Idle Tag를 달지 않는다. HitTiming 이벤트는 반격 공격 클립에만 넣는다.
///    BlockIdle의 전환 목록에서 반격 전환을 Blocking false 전환보다 위에 둔다. (같은 프레임에 둘 다 성립하기 때문)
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
    [Tooltip("방어할 때마다 얻는 보호막 수치. 보호막은 얻을 때마다 따로 걸리고, 피해를 먼저 막으며, " +
             "0 이하가 되거나 지속 턴(1 + 보호막 지속 증강 스택)이 끝나면 사라진다")]
    [Min(0)]
    [SerializeField] private int shieldAmount = 10;

    [Header("반격")]
    [Tooltip("반격 판정 UI (씬의 CounterUI). 반격 증강을 가졌을 때만 쓴다")]
    [SerializeField] private CounterUI counterUI;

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

    /// <summary>
    /// 보호막 어펙트를 건다. 이미 보호막이 있어도 합치지 않고 따로 건다.
    /// 지속 턴 = 1 + 보호막 지속 증강 스택 (증강이 없으면 1)
    /// </summary>
    private void ApplyShield()
    {
        KnightShieldDurationAugment duration = FindAugment<KnightShieldDurationAugment>();
        int turns = 1 + GetAugmentStack(duration);

        AddAffect(new ShieldAffect(shieldAmount, turns));
        Debug.Log($"[Knight] '{name}'가 보호막 {shieldAmount}을 얻었습니다. (지속 {turns}턴, 총 {Shield})", this);
    }

    /// <summary>
    /// 적의 공격이 들어오기 직전(적 공격의 타격 프레임)에 호출된다.
    /// 방어 중이고 반격 증강을 가졌으면 피해를 가로채고 반격 판정을 시작한다. 결과는 OnCounterJudged에서 처리한다.
    /// </summary>
    protected override bool InterceptHit(Character attacker, int damage, AttackType attackType)
    {
        if (!IsBlocking)
        {
            return false;
        }

        KnightCounterAugment counter = FindAugment<KnightCounterAugment>();
        if (counter == null)
        {
            return false;
        }

        if (counterUI == null)
        {
            Debug.LogWarning($"[Knight] '{name}'에 CounterUI가 연결되지 않아 반격 판정 없이 피해를 받습니다.", this);
            return false;
        }

        bool started = counterUI.Begin(counter.SliderDuration, counter.ZoneWidth, counter.ZoneStartMin, counter.ZoneStartMax,
            success => OnCounterJudged(success, counter, attacker, damage, attackType));
        if (started)
        {
            Debug.Log($"[Knight] '{name}'가 방어 중에 '{attacker.name}'의 공격을 받아 반격 판정을 시작합니다.", this);
        }
        return started;
    }

    /// <summary>
    /// 반격 판정 결과 처리. (게임 시간이 되돌려진 뒤 호출된다)
    /// 성공: 반격 공격 피해 예약 → 반격 트리거 → 방어 해제 → 적에게 반격당함. 실패: 가로챈 피해를 평소처럼 받는다.
    /// </summary>
    private void OnCounterJudged(bool success, KnightCounterAugment counter, Character attacker, int damage, AttackType attackType)
    {
        if (!success)
        {
            Debug.Log($"[Knight] '{name}'의 반격이 실패해 피해를 받습니다.", this);
            TakeDamage(damage, attackType);
            return;
        }

        Skill skill = counter.CounterSkill;
        int counterDamage = CalculateDamage(skill);

        // 반격 공격 피해는 반격 공격 클립의 타격 프레임(HitTiming)에 들어간다.
        WaitHitTiming(attacker, counterDamage, skill.attackType);
        if (!PlaySkill(skill.triggerName))
        {
            // 반격 트리거를 보내지 못했다. 적이 반격 대기에 갇히지 않도록 반격당함을 보내지 않고 일반 피격으로 처리한다.
            TakeDamage(damage, attackType);
            return;
        }

        Animator.SetBool(BlockingParamName, false);
        Debug.Log($"[Knight] '{name}'가 반격에 성공해 '{attacker.name}'의 피해 {damage}를 무시하고 반격합니다. " +
                  $"(반격 공격 {skill.attackType}, 피해량 {counterDamage} = 공격력 {AttackPower} x {skill.coefficient} + {skill.baseDamage})", this);

        attacker.PlayReaction(counter.CounteredTriggerName);
    }

    /// <summary>가진 메커니즘 증강 중 T 타입 증강을 찾는다. 없으면 null. (예: 반격 증강, 보호막 지속 증강)</summary>
    private T FindAugment<T>() where T : MechanismAugment
    {
        foreach (MechanismAugment augment in MechanismAugments)
        {
            if (augment is T found)
            {
                return found;
            }
        }
        return null;
    }
}
