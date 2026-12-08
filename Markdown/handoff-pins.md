# 인수인계 필수 항목 메모

작업 중 "인수인계에 반드시 넣어줘"라고 한 내용을 모아 두는 메모입니다. 인수인계 정리를 요청받으면 이 메모의 문장을 원문 그대로 반드시 포함합니다.

## 2026-12-08
- 스크립트는 현재 상태의 Tag가 Idle이고 다른 상태로 전환 중이 아니면 IDLE로 판단합니다.
- 딱 한 곳, 적 턴이 언제 끝나는지입니다. 지금 EnemyTurnRoutine은 바로 끝납니다. 적 행동이 생기면 TurnManager가 적 행동이 끝날 때까지 기다려야 하므로 이 부분을 고쳐야 합니다

### 나중에 추가할 사항
- IDLE 상태는 기본(basic), slash, pierce, hugedelay로 정의할 예정이며, 차후에 더 추가될 수 있다.
- 캐릭터가 늘어나면 캐릭터별 상태 컴포넌트(IsIdle, IsDead 등)를 만들고, TurnManager는 그 값만 물어보는 구조로 바꾼다.
- 해골(Skeleton)에도 Knight처럼 전용 Animator Controller를 만들고 행동용 트리거를 추가한다.
- 플레이어 조작은 나중에 턴제용으로 새로 만든다. 지금은 Starter Assets 3인칭 설정을 임시로 쓴다. 턴제 조작을 만든 뒤에는 Knight의 Starter Assets 컴포넌트(`ThirdPersonController`, `StarterAssetsInputs`, `PlayerInput`)를 정리하되, `CharacterController`는 이동에 쓸 수 있으니 남겨 둔다.
