using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 전투에 참여하는 모든 캐릭터의 부모 클래스. (Player, Monster 공통)
/// 1. 공격을 받으면 체력이 감소한다.
/// 2. 체력이 0 이하가 되면 사망한다.
/// 3. 스킬 애니메이션을 실행할 수 있다.
/// 4. 공격을 받으면 사망 여부를 먼저 확인해, 사망했으면 사망 애니메이션, 아니면 공격 타입에 맞는 피격 애니메이션을 실행한다.
/// 5. 스킬·피격 애니메이션을 실행하면 TurnManager에 시작을 알리고, 자기 Animator를 감시하다가
///    IDLE로 돌아오면 끝났다고 알린다. (TurnManager는 재생 중인 애니메이션이 모두 끝나면 턴을 넘긴다)
/// 6. 공격 피해는 바로 주지 않고 WaitHitTiming으로 예약해 두었다가, 공격 클립의 타격 프레임에 있는
///    Animation Event "HitTiming"이 호출될 때 대상에게 준다.
///    (오류 방지용 대비책: 공격 애니메이션이 끝날 때까지 이벤트가 오지 않으면 그때 경고와 함께 준다)
///
/// Animation Event (공격 클립의 타격 프레임, 공격 → basic 전환의 Exit Time보다 앞에 추가)
///  - Function: HitTiming (이 컴포넌트가 Animator와 같은 오브젝트에 있어야 호출된다)
///
/// Animator에 필요한 파라미터 (모든 캐릭터 공통)
///  - Hit (Trigger) + HitType (Int, 값 = AttackType 숫자): 피격
///  - Die (Trigger): 사망
/// </summary>
public class Character : MonoBehaviour
{
    private const string HitTriggerName = "Hit";
    private const string HitTypeParamName = "HitType";
    private const string DieTriggerName = "Die";

    [Tooltip("최대 체력")]
    [Min(1)]
    [SerializeField] private int maxHp = 100;

    [Tooltip("스킬 애니메이션을 재생할 Animator")]
    [SerializeField] private Animator animator;

    [Tooltip("씬의 TurnManager (애니메이션 시작·종료를 알린다)")]
    [SerializeField] private TurnManager turnManager;

    /// <summary>타격 프레임(HitTiming)에 줄 예약된 공격. 없으면 null.</summary>
    private PendingAttack pendingAttack;

    private class PendingAttack
    {
        public Character target;
        public int damage;
        public AttackType attackType;
    }

    public int MaxHp => maxHp;
    public int CurrentHp { get; private set; }
    public bool IsDead { get; private set; }
    public Animator Animator => animator;
    protected TurnManager TurnManager => turnManager;

    /// <summary>캐릭터 하나가 가질 수 있는 공격 스킬 최대 개수</summary>
    public const int MaxAttackSkills = 10;

    /// <summary>캐릭터 하나가 가질 수 있는 비공격 스킬 최대 개수</summary>
    public const int MaxNonAttackSkills = 10;

    /// <summary>
    /// 이 캐릭터가 가진 스킬 목록. (공격 스킬 최대 10개 + 비공격 스킬 최대 10개)
    /// Knight·Skeleton 같은 하위 클래스에서 스킬을 정의하고 이 속성을 재정의한다.
    /// </summary>
    public virtual IReadOnlyList<Skill> Skills => Array.Empty<Skill>();

    /// <summary>트리거 이름으로 스킬을 찾는다. 없으면 null.</summary>
    public Skill FindSkill(string triggerName)
    {
        foreach (Skill skill in Skills)
        {
            if (skill != null && skill.triggerName == triggerName)
            {
                return skill;
            }
        }
        return null;
    }

    protected virtual void Awake()
    {
        CurrentHp = maxHp;
    }

    protected virtual void Start()
    {
        if (turnManager == null)
        {
            Debug.LogWarning($"[Character] '{name}'에 TurnManager가 연결되지 않아 애니메이션 시작·종료를 알릴 수 없습니다.", this);
        }

        CheckSkillCount();
    }

    /// <summary>공격·비공격 스킬 개수가 최대 개수를 넘으면 경고한다.</summary>
    private void CheckSkillCount()
    {
        int attackCount = 0;
        int nonAttackCount = 0;
        foreach (Skill skill in Skills)
        {
            if (skill == null)
            {
                continue;
            }

            if (skill.isAttack)
            {
                attackCount++;
            }
            else
            {
                nonAttackCount++;
            }
        }

        if (attackCount > MaxAttackSkills)
        {
            Debug.LogWarning($"[Character] '{name}'의 공격 스킬이 {attackCount}개로 최대 {MaxAttackSkills}개를 넘습니다.", this);
        }

        if (nonAttackCount > MaxNonAttackSkills)
        {
            Debug.LogWarning($"[Character] '{name}'의 비공격 스킬이 {nonAttackCount}개로 최대 {MaxNonAttackSkills}개를 넘습니다.", this);
        }
    }

    /// <summary>
    /// 공격을 받아 피해량만큼 체력이 감소한다. (체력을 깎기 전에 AbsorbDamage로 보호막 등이 먼저 막는다)
    /// 0 이하가 되면 사망 애니메이션(Die), 아니면 공격 타입에 맞는 피격 애니메이션(Hit + HitType)을 실행한다.
    /// 보호막이 피해를 전부 막아도 피격 애니메이션은 실행한다.
    /// </summary>
    public void TakeDamage(int damage, AttackType attackType)
    {
        if (IsDead)
        {
            return;
        }

        damage = AbsorbDamage(damage);
        CurrentHp -= damage;
        Debug.Log($"[Character] '{name}'가 {attackType} 공격으로 {damage} 피해를 받았습니다. (체력 {CurrentHp}/{maxHp})", this);

        if (CurrentHp <= 0)
        {
            Die();
            return;
        }

        PlayHit(attackType);
    }

    /// <summary>
    /// 체력을 깎기 전에 피해를 먼저 막는다. 막고 남은 피해량을 돌려준다.
    /// 기본: 막지 않음. (Knight는 보호막으로 재정의)
    /// </summary>
    protected virtual int AbsorbDamage(int damage)
    {
        return damage;
    }

    /// <summary>피격 애니메이션: HitType에 공격 타입 숫자를 넣고 Hit 트리거를 보낸다.</summary>
    private void PlayHit(AttackType attackType)
    {
        if (animator == null)
        {
            Debug.LogWarning($"[Character] '{name}'에 Animator가 연결되지 않았습니다.", this);
            return;
        }

        if (!HasParameter(HitTriggerName, AnimatorControllerParameterType.Trigger)
            || !HasParameter(HitTypeParamName, AnimatorControllerParameterType.Int))
        {
            Debug.Log($"[Character] '{name}'에 '{HitTriggerName}'({attackType}) 트리거가 전달되었지만 대응하는 애니메이션이 없어 종료합니다.", this);
            return;
        }

        bool watch = CanWatchAnimation(HitTriggerName);
        animator.SetInteger(HitTypeParamName, (int)attackType);
        animator.SetTrigger(HitTriggerName);
        Debug.Log($"[Character] '{name}'가 Animator에 Trigger '{HitTriggerName}' (HitType {(int)attackType} = {attackType})를 보냈습니다.", this);

        if (watch)
        {
            WatchAnimation(HitTriggerName);
        }
    }

    /// <summary>
    /// 스킬 애니메이션 트리거를 보내고, 끝날 때까지 감시해 TurnManager에 알린다.
    /// 사망했거나, Animator가 없거나, Animator에 그 Trigger가 없으면 실행하지 않고 false를 돌려준다.
    /// 스킬을 언제 쓸지(버튼, 적 행동 등)는 자식 클래스가 정한다.
    /// </summary>
    protected bool PlaySkill(string triggerName)
    {
        if (IsDead)
        {
            Debug.Log($"[Character] '{name}'는 사망해서 스킬을 사용할 수 없습니다.", this);
            pendingAttack = null;
            return false;
        }

        bool watch = CanWatchAnimation(triggerName);
        if (!SendTrigger(triggerName))
        {
            pendingAttack = null;
            return false;
        }

        if (watch)
        {
            WatchAnimation(triggerName, isAttack: true);
        }
        else
        {
            // 끝을 감시할 수 없으면 대비책(애니메이션 끝에 피해)도 쓸 수 없으므로 예약된 피해를 바로 준다.
            ApplyPendingAttack("애니메이션 끝을 감시할 수 없어 바로");
        }
        return true;
    }

    /// <summary>
    /// 스킬로 대상에게 줄 피해를 예약한다. PlaySkill 전에 호출한다. (PlaySkill이 실패하면 예약은 취소된다)
    /// 피해는 Animation Event HitTiming(타격 프레임)이 호출될 때 들어간다.
    /// </summary>
    protected void WaitHitTiming(Character target, int damage, AttackType attackType)
    {
        pendingAttack = new PendingAttack { target = target, damage = damage, attackType = attackType };
    }

    /// <summary>
    /// Animation Event에서 호출한다. (공격 클립의 타격 프레임에 Function 이름 "HitTiming"으로 추가)
    /// 예약된 피해를 대상에게 준다.
    /// </summary>
    public void HitTiming()
    {
        ApplyPendingAttack(null);
    }

    /// <summary>예약된 피해를 대상에게 준다. reason이 있으면 이벤트 대신 대비책으로 준 것이라 경고한다.</summary>
    private void ApplyPendingAttack(string reason)
    {
        if (pendingAttack == null)
        {
            return;
        }

        PendingAttack attack = pendingAttack;
        pendingAttack = null;

        if (reason != null)
        {
            Debug.LogWarning($"[Character] '{name}'의 공격 클립에서 Animation Event 'HitTiming'이 호출되지 않아 {reason} 피해를 줍니다. " +
                             "클립의 타격 프레임(Exit Time 이전)에 HitTiming 이벤트가 있는지 확인하세요.", this);
        }

        if (attack.target == null)
        {
            Debug.LogWarning($"[Character] '{name}'가 공격할 대상이 없습니다.", this);
            return;
        }

        attack.target.TakeDamage(attack.damage, attack.attackType);
    }

    /// <summary>Animator에 이 이름의 Trigger 파라미터가 있는지 확인한다.</summary>
    protected bool HasTrigger(string triggerName)
    {
        return animator != null && HasParameter(triggerName, AnimatorControllerParameterType.Trigger);
    }

    /// <summary>
    /// Animator에 Trigger를 보낸다. Animator가 없거나 그 Trigger가 없으면 보내지 않고 false를 돌려준다.
    /// </summary>
    private bool SendTrigger(string triggerName)
    {
        if (animator == null)
        {
            Debug.LogWarning($"[Character] '{name}'에 Animator가 연결되지 않았습니다.", this);
            return false;
        }

        if (!HasParameter(triggerName, AnimatorControllerParameterType.Trigger))
        {
            Debug.Log($"[Character] '{name}'에 '{triggerName}' 트리거가 전달되었지만 대응하는 애니메이션이 없어 종료합니다.", this);
            return false;
        }

        animator.SetTrigger(triggerName);
        Debug.Log($"[Character] '{name}'가 Animator에 Trigger '{triggerName}'를 보냈습니다.", this);
        return true;
    }

    /// <summary>Animator에 이 이름과 종류의 파라미터가 있는지 확인한다.</summary>
    private bool HasParameter(string parameterName, AnimatorControllerParameterType type)
    {
        int hash = Animator.StringToHash(parameterName);
        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.nameHash == hash && parameter.type == type)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 트리거를 보내기 전에 끝을 판정할 수 있는지 확인한다.
    /// IDLE이 아닌 상태에서 시작하면 "IDLE에서 벗어남 → IDLE로 복귀"를 판정할 수 없어 감시하지 않는다.
    /// </summary>
    private bool CanWatchAnimation(string triggerName)
    {
        if (turnManager == null)
        {
            return false;
        }

        if (!turnManager.IsIdle(animator))
        {
            Debug.LogWarning($"[Character] '{name}'가 IDLE 상태가 아니라서 '{triggerName}' 애니메이션이 끝나는 것을 감시하지 않습니다.", this);
            return false;
        }
        return true;
    }

    /// <summary>
    /// TurnManager에 시작을 알리고, 애니메이션이 끝날 때까지 감시한다.
    /// isAttack이면 끝날 때까지 HitTiming이 호출되지 않은 피해를 끝나는 시점에 준다. (대비책)
    /// </summary>
    private void WatchAnimation(string triggerName, bool isAttack = false)
    {
        turnManager.NotifyAnimationStarted(this, triggerName);
        StartCoroutine(WatchAnimationRoutine(triggerName, isAttack));
    }

    /// <summary>
    /// 감시가 끝났을 때: 공격이면 남은 피해를 먼저 주고(피격 시작이 먼저 집계되도록), TurnManager에 끝났다고 알린다.
    /// </summary>
    private void FinishWatch(string triggerName, bool isAttack)
    {
        if (isAttack)
        {
            ApplyPendingAttack("공격 애니메이션이 끝날 때");
        }
        turnManager.NotifyAnimationFinished(this, triggerName);
    }

    /// <summary>
    /// 1) IDLE에서 벗어날 때까지 (시간 안에 시작되지 않으면 트리거를 지우고 끝난 것으로 본다)
    /// 2) 다시 IDLE로 돌아와 전환까지 끝날 때까지 기다린 뒤 TurnManager에 끝났다고 알린다.
    /// </summary>
    private IEnumerator WatchAnimationRoutine(string triggerName, bool isAttack)
    {
        float elapsed = 0f;
        while (turnManager.IsIdle(animator))
        {
            elapsed += Time.deltaTime;
            if (elapsed >= turnManager.AnimationStartTimeout)
            {
                Debug.LogWarning($"[Character] '{name}'의 '{triggerName}' 애니메이션이 {turnManager.AnimationStartTimeout}초 안에 시작되지 않았습니다. " +
                                 "IDLE 상태에서 이 트리거로 가는 전환이 있는지, 조건이 맞는지, Has Exit Time이 켜져 있지 않은지 확인하세요.", this);
                animator.ResetTrigger(triggerName);
                FinishWatch(triggerName, isAttack);
                yield break;
            }
            yield return null;
        }

        // 시작이 늦었으면 Has Exit Time 설정 실수일 가능성이 높으므로 경고한다.
        if (elapsed > turnManager.SlowStartWarningTime)
        {
            Debug.LogWarning($"[Character] '{name}'의 '{triggerName}' 애니메이션 시작이 {elapsed:0.00}초 늦었습니다. " +
                             "IDLE → 동작 전환에 Has Exit Time이 켜져 있는지 확인하세요.", this);
        }

        while (!turnManager.IsIdle(animator))
        {
            yield return null;
        }

        FinishWatch(triggerName, isAttack);
    }

    /// <summary>사망 처리 후 사망 애니메이션(Die)을 실행한다. 사망 애니메이션은 차후 추가 예정.</summary>
    private void Die()
    {
        IsDead = true;
        Debug.Log($"[Character] '{name}'가 사망했습니다.", this);
        SendTrigger(DieTriggerName);
    }
}
