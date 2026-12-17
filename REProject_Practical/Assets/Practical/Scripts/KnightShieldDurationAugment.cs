using UnityEngine;

/// <summary>
/// 기사 보호막 지속 증강 (메커니즘 증강).
/// 방어 스킬로 얻는 보호막의 지속 턴이 늘어난다. 지속 턴 = 1 + 스택 (스택마다 1턴 추가)
/// 처리는 Knight가 하고, 이 에셋은 Knight가 증강을 알아보는 표식으로만 쓴다. (설정값 없음)
/// 에셋 만들기: Project 창 우클릭 → Create → Augment → Mechanism → Knight Shield Duration
/// (만든 뒤 id와 최대 스택을 정하고 AugmentDatabase에 넣어야 증강 선택 후보에 나온다)
/// </summary>
[CreateAssetMenu(fileName = "KnightShieldDurationAugment", menuName = "Augment/Mechanism/Knight Shield Duration")]
public class KnightShieldDurationAugment : MechanismAugment
{
}
