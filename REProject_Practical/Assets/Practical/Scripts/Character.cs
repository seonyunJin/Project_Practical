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
/// 7. 버프·디버프(어펙트, SkillAffect) 목록을 가진다. 피해를 받으면 체력보다 어펙트(보호막 등)가 먼저 막고,
///    턴이 끝나면 각 어펙트에 알린다. 사라질 조건이 된 어펙트는 목록에서 지운다.
/// 8. 사망하면 사망하는 순간 Died, 사망 애니메이션이 끝나면 DeathFinished 이벤트로 알린다.
///    (승패 판정과 TurnManager 끄기는 이 이벤트를 받은 BattleManager가 한다)
/// 9. 예약된 공격이 대상에게 들어가기 직전에 대상의 InterceptHit을 부른다. 대상이 가로채면(예: 기사의 반격 판정)
///    피해를 주지 않고, 그 피해의 처리는 가로챈 쪽이 맡는다.
/// 10. 이미 다른 동작 중(IDLE 아님)인 캐릭터에게는 PlayReaction으로 감시 없이 트리거만 보낸다. (예: 반격당함)
///     그 동작을 시작한 감시가 IDLE 복귀까지 이어서 기다린다. 감시 없이 보낸 트리거는 일정 시간 안에
///     소비(전환에 쓰임)되지 않으면 오류를 알리고 지운다.
/// 11. 체력(최대 체력, 현재 체력)은 반드시 ChangeHp로만 바꾼다. 숫자가 실제로 바뀌면 HpChanged 이벤트로 알린다.
///     (체력 UI가 이 이벤트를 구독해 갱신한다. 나중에 회복 등을 추가할 때도 ChangeHp를 거친다)
/// 12. 총 보호막(Shield) 숫자가 실제로 바뀌면 ShieldChanged 이벤트로 알린다.
///     보호막은 어펙트 목록이 바뀌는 곳(AddAffect, AbsorbDamage, OnTurnEnded)에서만 바뀌므로, 이 함수들이
///     처리 전 보호막을 기억해 두었다가 NotifyShieldChanged로 비교한다. (보호막 UI가 이 이벤트를 구독해 갱신한다)
///
/// Animation Event (공격 클립의 타격 프레임, 공격 → basic 전환의 Exit Time보다 앞에 추가)
///  - Function: HitTiming (이 컴포넌트가 Animator와 같은 오브젝트에 있어야 호출된다)
///
/// Animator에 필요한 파라미터 (모든 캐릭터 공통)
///  - Hit (Trigger) + HitType (Int, 값 = AttackType 숫자): 피격
///  - Die (Trigger): 사망
/// Animator 상태 Tag
///  - Dead: 사망 상태. 이 상태의 재생이 끝까지 가면 사망 애니메이션이 끝난 것으로 본다.
/// </summary>
public class Character : MonoBehaviour
{
    private const string HitTriggerName = "Hit";
    private const string HitTypeParamName = "HitType";
    private const string DieTriggerName = "Die";
    private const string DeadTagName = "Dead";

    /// <summary>사망하는 순간 호출된다. (죽은 캐릭터 자신을 보낸다)</summary>
    public event Action<Character> Died;

    /// <summary>사망 애니메이션이 끝나면 호출된다. (죽은 캐릭터 자신을 보낸다)</summary>
    public event Action<Character> DeathFinished;

    /// <summary>최대 체력이나 현재 체력의 숫자가 실제로 바뀌면 호출된다. (체력이 바뀐 캐릭터 자신을 보낸다)</summary>
    public event Action<Character> HpChanged;

    /// <summary>총 보호막(Shield) 숫자가 실제로 바뀌면 호출된다. (보호막이 바뀐 캐릭터 자신을 보낸다)</summary>
    public event Action<Character> ShieldChanged;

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

    /// <summary>이 캐릭터에 걸린 어펙트(버프·디버프). 먼저 걸린 순서대로 처리한다.</summary>
    private readonly List<SkillAffect> affects = new List<SkillAffect>();

    public int MaxHp => maxHp;
    public int CurrentHp { get; private set; }
    public bool IsDead { get; private set; }

    /// <summary>현재 보호막 (보호막 어펙트 수치의 합, 없으면 0)</summary>
    public int Shield
    {
        get
        {
            int total = 0;
            foreach (SkillAffect affect in affects)
            {
                if (affect is ShieldAffect shield)
                {
                    total += shield.Amount;
                }
            }
            return total;
        }
    }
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
        ChangeHp(maxHp, maxHp);
    }

    /// <summary>
    /// 최대 체력과 현재 체력을 바꾼다. 체력을 바꾸는 유일한 경로다. (피격, 진행 데이터 적용, 나중에 추가할 회복 등)
    /// 최대 체력은 1 이상, 현재 체력은 최대 체력 이하로 맞춘다.
    /// 바꾸기 전과 후의 숫자가 다르면 HpChanged로 알린다.
    /// </summary>
    protected void ChangeHp(int newMaxHp, int newCurrentHp)
    {
        int oldMaxHp = maxHp;
        int oldCurrentHp = CurrentHp;

        maxHp = Mathf.Max(1, newMaxHp);
        CurrentHp = Mathf.Min(newCurrentHp, maxHp);

        if (maxHp != oldMaxHp || CurrentHp != oldCurrentHp)
        {
            HpChanged?.Invoke(this);
        }
    }

    protected virtual void Start()
    {
        if (turnManager == null)
        {
            Debug.LogWarning($"[Character] '{name}'에 TurnManager가 연결되지 않아 애니메이션 시작·종료를 알릴 수 없습니다.", this);
        }
        else
        {
            turnManager.TurnEnded += OnTurnEnded;
        }

        CheckSkillCount();
    }

    protected virtual void OnDestroy()
    {
        if (turnManager != null)
        {
            turnManager.TurnEnded -= OnTurnEnded;
        }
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
        ChangeHp(maxHp, CurrentHp - damage);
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
    /// 기본: 걸린 어펙트가 먼저 걸린 순서대로 막고, 사라질 조건이 된 어펙트(보호막 0 이하 등)를 지운다.
    /// </summary>
    protected virtual int AbsorbDamage(int damage)
    {
        int shieldBefore = Shield;
        foreach (SkillAffect affect in affects)
        {
            damage = affect.AbsorbDamage(this, damage);
        }
        RemoveExpiredAffects();
        NotifyShieldChanged(shieldBefore);
        return damage;
    }

    /// <summary>
    /// 어펙트를 건다. 이미 걸린 어펙트가 합칠 수 있으면(TryMerge) 합치고, 아니면 목록에 새로 추가한다.
    /// </summary>
    public void AddAffect(SkillAffect affect)
    {
        if (affect == null)
        {
            return;
        }

        int shieldBefore = Shield;
        foreach (SkillAffect current in affects)
        {
            if (current.TryMerge(affect))
            {
                Debug.Log($"[Affect] '{name}'의 '{current.AffectName}'에 새 효과가 합쳐졌습니다.", this);
                NotifyShieldChanged(shieldBefore);
                return;
            }
        }

        affects.Add(affect);
        Debug.Log($"[Affect] '{name}'에 '{affect.AffectName}'이 걸렸습니다.", this);
        NotifyShieldChanged(shieldBefore);
    }

    /// <summary>턴이 끝나면 각 어펙트에 알리고, 사라질 조건이 된 어펙트를 지운다.</summary>
    private void OnTurnEnded(TurnManager.TurnState endedTurn)
    {
        int shieldBefore = Shield;
        foreach (SkillAffect affect in affects)
        {
            affect.OnTurnEnd(this, endedTurn);
        }
        RemoveExpiredAffects();
        NotifyShieldChanged(shieldBefore);
    }

    /// <summary>처리 전 보호막(before)과 지금 보호막이 다르면 ShieldChanged로 알린다.</summary>
    private void NotifyShieldChanged(int before)
    {
        if (Shield != before)
        {
            ShieldChanged?.Invoke(this);
        }
    }

    /// <summary>사라질 조건(IsExpired)이 된 어펙트를 목록에서 지운다.</summary>
    private void RemoveExpiredAffects()
    {
        for (int i = affects.Count - 1; i >= 0; i--)
        {
            if (affects[i].IsExpired)
            {
                Debug.Log($"[Affect] '{name}'의 '{affects[i].AffectName}'이 사라졌습니다.", this);
                affects.RemoveAt(i);
            }
        }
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
        else
        {
            // 감시하지 않는 피격(예: 반격당함 중 반격 공격에 맞음)은 트리거가 제대로 쓰였는지만 확인한다.
            StartCoroutine(CheckTriggerConsumedRoutine(HitTriggerName,
                "현재 상태에서 Hit로 가는 전환(HitType 조건)이 있는지 확인하세요. (예: 반격당함·반격 대기 상태)"));
        }
    }

    /// <summary>
    /// 이미 다른 동작 중인 캐릭터에게 감시 없이 트리거만 보낸다. (예: 공격 중에 반격당함)
    /// 지금 동작을 시작한 감시가 IDLE 복귀까지 이어서 기다리므로 새 감시는 만들지 않는다.
    /// 트리거가 일정 시간 안에 소비되지 않으면 오류를 알리고 지운다. 보내지 못하면 false.
    /// </summary>
    public bool PlayReaction(string triggerName)
    {
        if (IsDead)
        {
            return false;
        }

        if (!SendTrigger(triggerName))
        {
            return false;
        }

        StartCoroutine(CheckTriggerConsumedRoutine(triggerName,
            $"현재 상태에서 '{triggerName}'로 가는 전환이 있는지 확인하세요."));
        return true;
    }

    /// <summary>
    /// 예약된 공격이 이 캐릭터에게 들어가기 직전에 호출된다. true를 돌려주면 피해를 주지 않고(가로챔),
    /// 그 피해의 처리는 이 캐릭터가 맡는다. (예: 기사의 반격 판정)
    /// 기본: 가로채지 않는다.
    /// </summary>
    protected virtual bool InterceptHit(Character attacker, int damage, AttackType attackType)
    {
        return false;
    }

    /// <summary>
    /// 감시 없이 보낸 트리거가 소비되었는지 확인한다. (전환에 쓰이면 꺼진다)
    /// Animation Start Timeout 안에 꺼지지 않으면 전환이 없는 설정 실수로 보고 오류를 알린 뒤 트리거를 지운다.
    /// (남겨 두면 나중에 그 전환이 있는 상태에 들어가는 순간 엉뚱하게 발동한다)
    /// </summary>
    private IEnumerator CheckTriggerConsumedRoutine(string triggerName, string hint)
    {
        float timeout = turnManager != null ? turnManager.AnimationStartTimeout : 1f;
        float elapsed = 0f;
        while (elapsed < timeout)
        {
            if (animator == null || !animator.GetBool(triggerName))
            {
                yield break;
            }
            elapsed += Time.deltaTime;
            yield return null;
        }

        if (animator != null && animator.GetBool(triggerName))
        {
            Debug.LogError($"[Character] '{name}'의 '{triggerName}' 트리거가 {timeout}초 안에 소비되지 않아 지웁니다. {hint}", this);
            animator.ResetTrigger(triggerName);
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

        // 대상이 가로채면(예: 반격 판정) 피해 처리는 대상이 맡는다.
        if (attack.target.InterceptHit(this, attack.damage, attack.attackType))
        {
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
            Debug.Log($"[Character] '{name}'의 '{triggerName}' 애니메이션에 새로운 감시가 발생하지 않았습니다. (IDLE 상태가 아님)", this);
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

    /// <summary>
    /// 사망 처리 후 사망 애니메이션(Die)을 실행하고 Died 이벤트로 알린다.
    /// 사망 애니메이션이 끝날 때까지 감시하다가 DeathFinished 이벤트로 알린다.
    /// </summary>
    private void Die()
    {
        IsDead = true;
        Debug.Log($"[Character] '{name}'가 사망했습니다.", this);
        SendTrigger(DieTriggerName);

        Died?.Invoke(this);
        StartCoroutine(WatchDeathAnimationRoutine());
    }

    /// <summary>
    /// 1) Tag가 Dead인 상태에 들어갈 때까지 (시간 안에 들어가지 않으면 경고하고 끝난 것으로 본다)
    /// 2) 그 상태의 재생이 끝까지 갈 때까지 기다린 뒤 DeathFinished로 알린다.
    /// 시간 제한은 턴 진행과 같은 TurnManager의 Animation Start Timeout을 쓴다.
    /// </summary>
    private IEnumerator WatchDeathAnimationRoutine()
    {
        if (animator != null)
        {
            float timeout = turnManager != null ? turnManager.AnimationStartTimeout : 1f;
            float elapsed = 0f;
            while (!IsInDeadState())
            {
                elapsed += Time.deltaTime;
                if (elapsed >= timeout)
                {
                    Debug.LogWarning($"[Character] '{name}'의 사망 애니메이션이 {timeout}초 안에 시작되지 않아 끝난 것으로 봅니다. " +
                                     $"Animator에 '{DieTriggerName}' 트리거와 사망 상태로 가는 전환이 있는지, 사망 상태의 Tag가 '{DeadTagName}'인지 확인하세요.", this);
                    DeathFinished?.Invoke(this);
                    yield break;
                }
                yield return null;
            }

            while (IsInDeadState() && animator.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f)
            {
                yield return null;
            }
        }

        Debug.Log($"[Character] '{name}'의 사망 애니메이션이 끝났습니다.", this);
        DeathFinished?.Invoke(this);
    }

    /// <summary>전환 중이 아니고, 현재 상태에 Dead Tag가 붙어 있으면 사망 상태로 본다.</summary>
    private bool IsInDeadState()
    {
        return !animator.IsInTransition(0) && animator.GetCurrentAnimatorStateInfo(0).IsTag(DeadTagName);
    }
}
