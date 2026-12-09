using UnityEngine;

/// <summary>
/// 전투 정보를 관리한다. 씬의 관리용 오브젝트에 붙인다.
/// 현재는 전투 상대(적) 정보만 가지고 있다.
/// </summary>
public class BattleManager : MonoBehaviour
{
    [Tooltip("이번 전투의 적")]
    [SerializeField] private Monster enemy;

    public Monster Enemy => enemy;

    private void Awake()
    {
        if (enemy == null)
        {
            Debug.LogWarning("[Battle] Enemy가 지정되지 않았습니다.", this);
        }
    }
}
