---
summary: MPPM 여러 에디터 중 포커스 없는 에디터는 QueueStateEvent 키가 Keyboard 상태에만 남고 InputAction은 반응하지 않음
status: active
updated: 2026-12-23
source: Task-20261220-244
---

# 포커스 없는 에디터의 입력 주입

## 언제 읽나

MPPM 메인·가상 에디터에 스크립트로 키 입력(`InputSystem.QueueStateEvent`)을 넣어 다인 플레이를 재현하는데, 한 에디터만 F·Space 같은 입력이 무시될 때.

## 증상

- `Keyboard.current.fKey.isPressed`는 true인데 `InputAction.IsPressed()`는 false, phase는 Waiting이다.
- `Application.isFocused=false`인 에디터(대개 메인 에디터)에서만 생긴다. 가상 플레이어 창은 정상일 수 있다.
- `InputSystem.EnableDevice`나 backgroundBehavior를 IgnoreFocus로 바꿔도 풀리지 않았다(Unity 6000.3.25f1).

## 대처

키를 누르기 직전에 해당 에디터의 GameView 창에 `EditorWindow.Focus()`를 호출한다(`UnityEditor.GameView` 타입은 리플렉션으로 가져온다). 포커스가 돌아온 뒤 넣은 입력은 InputAction까지 전달된다.

여러 창의 키 타이밍을 비교할 때는 에디터마다 테스트용 `InputSystem.AddDevice<Keyboard>()`를 만들고 해당 장치에 입력한다. 포커스 전환 중 홀드가 중간에 풀리는 시도가 있어, 실제 장치 키와 게임의 홀드 판정을 함께 기록하고 입력이 끊긴 시도는 다시 실행한다. Play Mode가 끝나면 테스트 장치를 해제한다.

## 확인 방법

같은 프레임에 `fKey.isPressed`와 `InputAction.IsPressed()`를 함께 읽어 둘 다 true인지 본다. 게임 판정 실패로 오인하지 않는다.
