using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 증강 선택을 처리한다. 씬의 관리용 오브젝트에 붙인다.
/// 1. 증강 목록(AugmentData, 최대 20개)을 가진다.
/// 2. 증강 선택 UI(EnhanceUI)의 버튼에서 SelectAugment(번호)를 호출하면, 그 번호의 증강을 선택한다.
///    (버튼 > On Click()에 이 함수를 연결하고 목록 번호(0부터)를 적는다)
/// 3. 한 전투에서 한 번만 선택할 수 있다. 선택하면 AugmentSelected 이벤트로 알린다.
/// (선택한 증강을 진행 데이터에 저장하는 부분은 ProgressManager를 만든 뒤 추가한다)
/// </summary>
public class AugmentManager : MonoBehaviour
{
    /// <summary>증강 목록 최대 개수</summary>
    public const int MaxAugments = 20;

    [Tooltip("증강 목록 (최대 20개). 버튼 번호(0부터)가 이 목록의 번호다")]
    [SerializeField] private List<AugmentData> augments = new List<AugmentData>();

    /// <summary>이번 전투에서 이미 증강을 선택했는지</summary>
    private bool selected;

    public IReadOnlyList<AugmentData> Augments => augments;

    /// <summary>증강을 선택하면 호출된다. (선택한 증강을 보낸다)</summary>
    public event Action<AugmentData> AugmentSelected;

    /// <summary>
    /// 버튼에서 호출한다. 목록에서 index 번호의 증강을 선택한다.
    /// 번호가 목록을 벗어나거나 이미 선택했으면 무시한다.
    /// </summary>
    public void SelectAugment(int index)
    {
        if (selected)
        {
            Debug.Log("[Augment] 이미 증강을 선택해서 입력을 무시했습니다.", this);
            return;
        }

        if (index < 0 || index >= augments.Count || augments[index] == null)
        {
            Debug.LogWarning($"[Augment] 증강 목록에 {index}번이 없습니다. (목록 {augments.Count}개)", this);
            return;
        }

        selected = true;
        AugmentData augment = augments[index];
        Debug.Log($"[Augment] {index}번 증강 선택: {augment.Description}", this);
        AugmentSelected?.Invoke(augment);
    }

#if UNITY_EDITOR
    // 인스펙터에서 목록이 최대 개수를 넘으면 잘라낸다.
    private void OnValidate()
    {
        if (augments != null && augments.Count > MaxAugments)
        {
            Debug.LogWarning($"[Augment] 증강 목록은 최대 {MaxAugments}개입니다. 넘는 칸은 지웁니다.", this);
            augments.RemoveRange(MaxAugments, augments.Count - MaxAugments);
        }
    }
#endif
}
