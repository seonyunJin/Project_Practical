using UnityEngine;

/// <summary>
/// 기사(Knight) 전용 메커니즘 증강 기능 모음. Knight 오브젝트에 같이 붙인다.
/// 1. 메커니즘 증강의 기능은 캐릭터마다 고유하므로, 캐릭터별 증강 클래스(이 클래스)에서 정의한다.
/// 2. 증강 쪽에서는 증강 id만 전달받고, Apply(id)가 id에 맞는 기능을 켠다.
/// 3. 증강이 Knight의 값이나 동작을 바꿔야 하면, Knight에 그 부분만 함수로 열어 두고 여기서 호출한다.
/// (진행 데이터에서 id를 받아 씬 시작 시 Apply를 호출하는 부분은 이후 구현한다)
/// </summary>
[RequireComponent(typeof(Knight))]
public class KnightAugment : MonoBehaviour
{
    // Knight 메커니즘 증강 id. 데이터 테이블의 id와 맞추고, 증강을 정하면 여기에 이름을 붙여 추가한다.
    // 예: public const int ShieldBoost = 1;

    private Knight knight;

    private void Awake()
    {
        knight = GetComponent<Knight>();
    }

    /// <summary>id에 맞는 Knight 메커니즘 증강 기능을 켠다.</summary>
    public void Apply(int id)
    {
        switch (id)
        {
            default:
                Debug.LogWarning($"[KnightAugment] '{knight.name}'에 메커니즘 증강 id {id}가 정의되어 있지 않습니다.", this);
                break;
        }
    }
}
