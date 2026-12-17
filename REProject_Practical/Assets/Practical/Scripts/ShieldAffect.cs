using UnityEngine;

/// <summary>
/// 보호막 (버프).
/// 1. 피해를 체력보다 먼저 막는다.
/// 2. 다시 얻어도 기존 보호막과 합치지 않고 따로 걸린다. 보호막마다 자기 수치와 남은 턴을 가진다.
///    피해는 먼저 걸린 보호막부터 막는다. (Character가 어펙트를 먼저 걸린 순서대로 처리한다)
///    캐릭터의 총 보호막(Character.Shield)은 걸린 보호막 수치의 합이다.
/// 3. 지속 턴(기본 1): 적 턴이 끝날 때마다 1씩 줄고 0이 되면 사라진다. 수치가 0 이하가 되어도 바로 사라진다.
///    (Knight는 보호막 지속 증강 KnightShieldDurationAugment의 스택만큼 지속 턴을 늘린다)
/// </summary>
public class ShieldAffect : SkillAffect
{
    /// <summary>남은 보호막 수치</summary>
    public int Amount { get; private set; }

    public override string AffectName => "보호막";
    public override bool IsBuff => true;
    public override bool IsExpired => base.IsExpired || Amount <= 0;

    /// <param name="amount">보호막 수치</param>
    /// <param name="turns">지속 턴 (적 턴이 끝날 때마다 1씩 준다)</param>
    public ShieldAffect(int amount, int turns = 1)
    {
        Amount = amount;
        TickOn = TurnManager.TurnState.EnemyTurn;
        RemainingTurns = turns;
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
        Debug.Log($"[Affect] '{owner.name}'의 보호막이 피해 {absorbed}을 막았습니다. (이 보호막 남은 수치 {Amount}, 남은 턴 {RemainingTurns})", owner);
        return damage - absorbed;
    }
}
