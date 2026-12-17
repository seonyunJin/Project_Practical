using UnityEngine;

/// <summary>
/// 모든 증강의 부모. 증강 하나 = ScriptableObject 에셋 하나.
/// 1. 진행 데이터에는 id와 스택(같은 증강을 선택한 횟수)만 저장한다. 증강 정의(이 에셋)에는 판마다 바뀌는 값을 두지 않는다.
///    (에디터에서 플레이 중에 에셋 값을 바꾸면 파일에 그대로 남기 때문)
/// 2. 증강을 선택하면 ProgressManager가 OnSelected를 호출한다. 증강 종류마다 재정의해 진행 데이터에 효과를 반영한다.
/// 3. 분류: Augment ─ StatusAugment (능력치 증강)
///                 └ MechanismAugment (메커니즘 증강, 증강 하나당 자식 클래스 하나)
/// </summary>
public abstract class Augment : ScriptableObject
{
    [Tooltip("증강 id. 진행 데이터에 저장되고, 나중에 이 id로 증강을 찾는다. 증강마다 서로 달라야 한다. " +
             "(지금은 테스트용으로 인스펙터에서 입력하고, 데이터 테이블이 생기면 그 값으로 정의한다)")]
    [SerializeField] private int id;

    [Tooltip("증강 이름. 증강 선택 버튼에 표시된다. 비어 있으면 증강 종류별 설명(예: 공격력 +1)이나 에셋 파일 이름을 쓴다")]
    [SerializeField] private string displayName;

    [Tooltip("증강 아이콘. 선택한 증강을 보여 주는 화면 우측 하단 아이콘 칸에 표시된다. (비어 있으면 빈 흰 이미지로 표시)")]
    [SerializeField] private Sprite icon;

    [Tooltip("같은 증강을 최대 몇 번 선택할 수 있는지. 1이면 중첩 불가. (나중에 데이터 테이블로 재정의한다)")]
    [Min(1)]
    [SerializeField] protected int maxStack = 1;

    [Tooltip("증강 선택 후보로 뽑힐 가중치. 클수록 자주 나온다. 0이면 후보에 나오지 않는다")]
    [Min(0f)]
    [SerializeField] private float weight = 1f;

    public int Id => id;
    public string DisplayName => displayName;
    public Sprite Icon => icon;
    public int MaxStack => maxStack;
    public float Weight => weight;

    /// <summary>로그용 설명. 기본: 이름이 있으면 이름, 없으면 에셋 파일 이름.</summary>
    public virtual string Description => string.IsNullOrEmpty(displayName) ? name : displayName;

    /// <summary>
    /// 증강을 선택해 진행 데이터에 추가(또는 스택 증가)한 직후 호출된다.
    /// 기본: 아무것도 하지 않는다. (능력치 증강은 증가값을 진행 데이터에 더한다)
    /// </summary>
    public virtual void OnSelected(ProgressData data)
    {
    }
}
