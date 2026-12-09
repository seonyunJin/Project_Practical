using UnityEngine;

/// <summary>
/// 전투에 참여하는 모든 캐릭터의 부모 클래스. (Player, Monster 공통)
/// 1. 공격을 받으면 체력이 감소한다.
/// 2. 체력이 0 이하가 되면 사망한다.
/// 3. 스킬 애니메이션을 실행할 수 있다.
/// (현재는 Debug 메시지로만 알린다)
/// </summary>
public class Character : MonoBehaviour
{
    [Tooltip("최대 체력")]
    [Min(1)]
    [SerializeField] private int maxHp = 100;

    [Tooltip("스킬 애니메이션을 재생할 Animator")]
    [SerializeField] private Animator animator;

    public int MaxHp => maxHp;
    public int CurrentHp { get; private set; }
    public bool IsDead { get; private set; }
    public Animator Animator => animator;

    protected virtual void Awake()
    {
        CurrentHp = maxHp;
    }

    /// <summary>
    /// 공격을 받아 피해량만큼 체력이 감소한다. 0 이하가 되면 사망한다.
    /// </summary>
    public void TakeDamage(int damage)
    {
        if (IsDead)
        {
            return;
        }

        CurrentHp -= damage;
        Debug.Log($"[Character] '{name}'가 {damage} 피해를 받았습니다. (체력 {CurrentHp}/{maxHp})", this);

        if (CurrentHp <= 0)
        {
            Die();
        }
    }

    /// <summary>
    /// 스킬 애니메이션 트리거를 보낸다. 사망했거나 Animator가 없으면 실행하지 않고 false를 돌려준다.
    /// 스킬을 언제 쓸지(버튼, 적 행동 등)는 자식 클래스가 정한다.
    /// </summary>
    protected bool PlaySkill(string triggerName)
    {
        if (IsDead)
        {
            Debug.Log($"[Character] '{name}'는 사망해서 스킬을 사용할 수 없습니다.", this);
            return false;
        }

        if (animator == null)
        {
            Debug.LogWarning($"[Character] '{name}'에 Animator가 연결되지 않았습니다.", this);
            return false;
        }

        animator.SetTrigger(triggerName);
        Debug.Log($"[Character] '{name}'가 스킬 '{triggerName}'를 사용했습니다.", this);
        return true;
    }

    private void Die()
    {
        IsDead = true;
        Debug.Log($"[Character] '{name}'가 사망했습니다.", this);
    }
}
