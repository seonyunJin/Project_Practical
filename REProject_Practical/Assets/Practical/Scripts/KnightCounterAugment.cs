using UnityEngine;

/// <summary>
/// 기사 반격 증강 (메커니즘 증강).
/// 기사가 방어 중에 적의 공격이 들어오는 순간(적 공격의 타격 프레임) 게임 시간을 멈추고 반격 판정 슬라이더를 띄운다.
/// 성공하면 그 공격의 피해를 무시하고 반격 → 반격 공격으로 적에게 피해를 준다. 실패하면 평소처럼 피해를 받는다.
/// 처리는 Knight가 하고, 이 에셋에는 설정값만 둔다. (판마다 바뀌는 값은 두지 않는다)
/// 에셋 만들기: Project 창 우클릭 → Create → Augment → Mechanism → Knight Counter
/// (만든 뒤 id를 정하고 AugmentDatabase에 넣어야 증강 선택 후보에 나온다)
/// </summary>
[CreateAssetMenu(fileName = "KnightCounterAugment", menuName = "Augment/Mechanism/Knight Counter")]
public class KnightCounterAugment : MechanismAugment
{
    [Header("반격 공격")]
    [Tooltip("반격 공격 설정. 트리거 이름은 기사 Animator의 반격 트리거(BlockIdle → 반격 → 반격 공격)이고, " +
             "피해량 = 공격력 x 계수 + 기본 피해량, 공격 타입은 적의 피격 애니메이션(HitType)에 쓰인다")]
    [SerializeField] private Skill counterSkill = new Skill("Counter", AttackType.Slash);

    [Tooltip("반격당한 적에게 보내는 트리거 이름 (적 Animator: 공격 상태 → 반격당함)")]
    [SerializeField] private string counteredTriggerName = "Countered";

    [Header("반격 판정 슬라이더")]
    [Tooltip("표시기가 바의 처음부터 끝까지 가는 시간(초). 판정 중에는 게임 시간이 멈추므로 실제 시간 기준이다")]
    [Min(0.1f)]
    [SerializeField] private float sliderDuration = 2f;

    [Tooltip("성공 구간의 폭 (바 전체 = 1)")]
    [Range(0.01f, 1f)]
    [SerializeField] private float zoneWidth = 0.15f;

    [Tooltip("성공 구간 시작 위치의 랜덤 범위 최솟값 (바 전체 = 1)")]
    [Range(0f, 1f)]
    [SerializeField] private float zoneStartMin = 0.3f;

    [Tooltip("성공 구간 시작 위치의 랜덤 범위 최댓값 (바 전체 = 1). 구간 끝이 1을 넘으면 1에서 자른다")]
    [Range(0f, 1f)]
    [SerializeField] private float zoneStartMax = 0.8f;

    public Skill CounterSkill => counterSkill;
    public string CounteredTriggerName => counteredTriggerName;
    public float SliderDuration => sliderDuration;
    public float ZoneWidth => zoneWidth;
    public float ZoneStartMin => zoneStartMin;
    public float ZoneStartMax => zoneStartMax;
}
