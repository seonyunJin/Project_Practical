using UnityEngine;

/// <summary>
/// 보호막 (버프).
/// 1. 피해를 체력보다 먼저 막는다.
/// 2. 다시 얻으면 수치가 더해진다.
/// 3. 1턴 지속: 적 턴이 끝나면 사라진다. 수치가 0 이하가 되어도 바로 사라진다.
/// </summary>
public class ShieldAffect : StatusAffect
{
    /// <summary>남은 보호막 수치</summary>
    public int Amount { get; private set; }

    public override string AffectName => "보호막";
    public override bool IsBuff => true;
    public override bool IsExpired => base.IsExpired || Amount <= 0;

    public ShieldAffect(int amount)
    {
        Amount = amount;
        TickOn = TurnManager.TurnState.EnemyTurn;
        RemainingTurns = 1;
    }

    /// <summary>막은 만큼 보호막이 줄고, 막고 남은 피해를 돌려준다.</summary>
    public override int AbsorbDamage(Character owner, int damage)
    {
        if (Amount <= 0 || damage <= 0)
        {
            return damage;
        }

        int absorbed = Mathf.Min(Amount, damage);
        Amount -= absorbed;
        Debug.Log($"[Affect] '{owner.name}'의 보호막이 피해 {absorbed}을 막았습니다. (남은 보호막 {Amount})", owner);
        return damage - absorbed;
    }

    /// <summary>보호막끼리는 수치를 더한다.</summary>
    public override bool TryMerge(StatusAffect other)
    {
        if (other is not ShieldAffect shield)
        {
            return false;
        }

        Amount += shield.Amount;
        return true;
    }
}
