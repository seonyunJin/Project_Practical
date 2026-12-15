using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 게임의 모든 증강 목록. (에셋 하나, ProgressManager가 참조한다)
/// 진행 데이터에는 증강 id만 남으므로, 전투 시작 시 이 목록에서 id로 증강 에셋을 찾는다.
/// 새 증강 에셋을 만들면 이 목록에도 넣어야 한다.
/// 에셋 만들기: Project 창 우클릭 → Create → Augment → Database
/// </summary>
[CreateAssetMenu(fileName = "AugmentDatabase", menuName = "Augment/Database")]
public class AugmentDatabase : ScriptableObject
{
    [Tooltip("게임의 모든 증강 에셋. id가 서로 달라야 한다")]
    [SerializeField] private List<Augment> augments = new List<Augment>();

    public IReadOnlyList<Augment> Augments => augments;

    /// <summary>id로 증강을 찾는다. 없으면 null.</summary>
    public Augment Find(int id)
    {
        foreach (Augment augment in augments)
        {
            if (augment != null && augment.Id == id)
            {
                return augment;
            }
        }
        return null;
    }

#if UNITY_EDITOR
    // 인스펙터에서 목록을 바꾸면 같은 id가 두 번 들어갔는지 확인한다.
    // (증강 에셋 쪽에서 id를 바꾼 경우에는 확인되지 않으므로, 이 목록을 다시 수정하면 확인된다)
    private void OnValidate()
    {
        HashSet<int> ids = new HashSet<int>();
        foreach (Augment augment in augments)
        {
            if (augment != null && !ids.Add(augment.Id))
            {
                Debug.LogWarning($"[AugmentDatabase] 증강 id {augment.Id}가 두 번 이상 들어 있습니다. ('{augment.name}')", this);
            }
        }
    }
#endif
}
