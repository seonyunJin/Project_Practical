/// <summary>
/// 캐릭터에 걸리는 버프·디버프(어펙트)의 부모 클래스.
/// Character가 어펙트 목록을 가지고, 피해를 받을 때와 턴이 끝날 때 각 어펙트에 알린다.
/// 하위 클래스는 필요한 시점의 함수만 재정의한다. (예: 보호막은 AbsorbDamage, TryMerge, IsExpired)
/// </summary>
public abstract class StatusAffect
{
    /// <summary>어펙트 이름 (로그용)</summary>
    public abstract string AffectName { get; }

    /// <summary>버프면 true, 디버프면 false</summary>
    public abstract bool IsBuff { get; }

    /// <summary>이 턴이 끝날 때 남은 턴 수를 1 줄인다.</summary>
    public TurnManager.TurnState TickOn { get; protected set; }

    /// <summary>남은 턴 수. 0 이하가 되면 사라진다.</summary>
    public int RemainingTurns { get; protected set; }

    /// <summary>사라질 조건. 기본: 남은 턴 수가 0 이하</summary>
    public virtual bool IsExpired => RemainingTurns <= 0;

    /// <summary>
    /// 피해를 받을 때 체력을 깎기 전에 호출된다. 막고 남은 피해량을 돌려준다.
    /// 기본: 아무것도 막지 않는다.
    /// </summary>
    public virtual int AbsorbDamage(Character owner, int damage)
    {
        return damage;
    }

    /// <summary>
    /// 같은 캐릭터에 새 어펙트가 걸릴 때, 이미 있는 이 어펙트와 합칠 수 있으면 합치고 true를 돌려준다.
    /// 기본: 합치지 않는다. (새 어펙트가 목록에 따로 추가된다)
    /// </summary>
    public virtual bool TryMerge(StatusAffect other)
    {
        return false;
    }

    /// <summary>턴이 끝날 때 호출된다. 끝난 턴이 TickOn이면 남은 턴 수를 1 줄인다.</summary>
    public virtual void OnTurnEnd(Character owner, TurnManager.TurnState endedTurn)
    {
        if (endedTurn == TickOn)
        {
            RemainingTurns--;
        }
    }
}
