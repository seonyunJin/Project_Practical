/// <summary>
/// 메커니즘 증강의 부모. 캐릭터의 스킬을 강화하는 증강이다.
/// 1. 증강 하나당 이 클래스를 상속한 자식 클래스 하나를 만든다.
/// 2. 최대 스택 기본값은 1(중첩 불가)이다.
/// 3. 증강 에셋에는 설정값만 둔다. 효과 처리는 그 캐릭터 클래스가 Player.MechanismAugments에서 자기 증강을 찾아 한다.
///    (예: KnightCounterAugment → Knight가 방어 중 피격 시 반격 판정)
/// </summary>
public abstract class MechanismAugment : Augment
{
}
