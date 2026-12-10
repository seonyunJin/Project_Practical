# Project_Practical

턴제 기반 백뷰 액션 게임 (Unity 6000.4.0f1, URP).

## 언어

- 모든 대화, 질문 대화상자, 요약은 한국어로 작성한다.
- 코드 주석과 인수인계 노트도 한국어로 작성한다.

## 폴더 구조

| 경로 | 내용 |
| --- | --- |
| `REProject_Practical/` | Unity 프로젝트 (git 저장소 루트는 그 한 단계 위) |
| `REProject_Practical/Assets/Scripts/` | 직접 작성한 게임 스크립트 (TurnManager, Character 계층, BattleManager, UIManager 등) |
| `REProject_Practical/Assets/Scenes/` | 작업 씬 |
| `Markdown/` | 날짜별 인수인계 노트(`YYYY-MM-DD.md`), 인수인계 필수 항목 메모(`handoff-pins.md`) |
| `Image/` | 문서용 이미지 |
| `.claude/skills/` | 프로젝트 스킬 (`handoff-include`, `handoff-later`) |

`Starter Assets`, `Kevin Iglesias`, `TextMesh Pro`, `TutorialInfo`, `VARCO3DImports`는 외부 에셋이므로 요청이 없으면 수정하지 않는다.

## 기능 구현 규칙

- 요청받은 것만 구현한다. 동작에 꼭 필요한 최소한의 추가는 무엇을 넣었는지 밝힌다.
- 기능을 만든 뒤에는 항상 마지막에 **정의되지 않은 사항** 목록을 짧게 정리한다. 사용자가 정하지 않은 부분은 승인 전까지 구현하지 않는다.
- 게임 설계 결정(수치, 규칙, 연출 등)은 사용자가 한다.

## 보류된 설계 (관련 작업이 시작되면 사용자에게 먼저 알린다)

- **적 턴**: TurnManager는 턴 순서만 관리한다. 적 턴은 임시로 `WaitForSeconds(tempEnemyTurnDuration)`(기본 5초, TurnManager.cs에 TODO 표시)만 기다린다. 적 행동/AI 작업이 시작되면 이 임시 대기와 `tempEnemyTurnDuration` 필드를 지워야 한다고 먼저 알리고, "적 행동 실행 → 끝날 때까지 대기"(`PlayAndWait` 재사용)로 바꾼다.
- **IDLE 상태**: Animator 상태 Tag `Idle`로 IDLE을 판단한다. IDLE 종류(basic, slash, pierce, hugedelay 등)는 나중에 자세(stance) 기반 스킬에 쓸 예정이다. 지금은 기본 게임 시스템이 우선이므로 요청 없이 IDLE/자세 로직을 확장하지 않는다.
- **Animator.CrossFade**: 행동/상태가 많아져 트리거 전환 관리가 어려워지면 그때 CrossFade 전환을 제안한다. 인수인계 노트의 할 일로는 적지 않는다.

## 커밋 규칙

- 서머리(첫 줄): `진선윤(yyyy-mm-dd)` (커밋하는 날짜)
- 디스크립션(본문): 관련 변경 내용을 키워드로 쉼표 나열. 예: `인수인계 문서 수정, 에디터 연결 완료 처리`
- 큰 바이너리 에셋(.png .tif .fbx .usdz .psd .wav 등)은 Git LFS로 관리할 예정이다. 단, `git lfs track`이나 `git lfs migrate` 같은 LFS 설정 작업은 **반드시 사용자에게 먼저 물어본 뒤** 진행한다. 이미 push된 이력이 있으므로 이력 재작성은 특히 주의한다.

## 인수인계 노트

- 작업일마다 `Markdown/YYYY-MM-DD.md`를 작성한다. 형식은 기존 노트(예: `Markdown/2026-12-09.md`)를 따른다.
- 하루 중에는 작성하지 않는다. 사용자가 하루 끝에 "인수인계 정리"를 요청할 때 한 번에 작성한다.
- 작성 전에 `Markdown/handoff-pins.md`의 해당 날짜 섹션을 읽고, 그 문장을 **원문 그대로** 노트에 넣는다.
- "커밋 안 함", "테스트 안 함", "컴파일 안 함" 같은 문장은 쓰지 않는다. 커밋·컴파일·플레이 테스트는 사용자가 직접 한다.
- 노트를 다듬을 때도 앞으로 할 일(다음 작업, 나중에 추가할 사항)은 지우지 않는다.
- 필수 항목 메모 관리는 프로젝트 스킬 `handoff-include`(인수인계 메모 요청), `handoff-later`(나중에 추가할 사항)가 맡는다.
