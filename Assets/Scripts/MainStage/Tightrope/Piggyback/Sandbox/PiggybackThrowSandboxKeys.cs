using CurtainCall.Player;
using UnityEngine.InputSystem;

namespace CurtainCall.Tightrope.Sandbox
{
    /// <summary>
    /// 목마 던지기 테스트 씬 전용 키. 맥(F키가 기능키로 잡히는 키보드)에서도 누를 수 있게 일반 키만 쓰고,
    /// 게임 입력 에셋(WASD·Space·F·Shift·Ctrl·Z·X·T·Q·E·1·2)과 음성 음소거(M), 기존 디버그 키(P·B·R·K·L·O)와 겹치지 않게 골랐다.
    /// 입력 에셋·공통 설정·InputGate 해제 키에는 넣지 않는다(실제 게임에 반영하지 않음). 개발 빌드·에디터에서만, UI가 입력을 막는 동안은 받지 않는다.
    /// </summary>
    static class PiggybackThrowSandboxKeys
    {
        public const Key Panel = Key.H, HealAll = Key.N, Respawn = Key.Y;
        public const Key RoleNone = Key.Digit7, RoleBotThrows = Key.Digit8, RoleBotIsThrown = Key.Digit9;
        public const Key BotJump = Key.V, BotThrow = Key.G;
        public const Key BotForward = Key.UpArrow, BotBack = Key.DownArrow, BotLeft = Key.LeftArrow, BotRight = Key.RightArrow;

        static bool Active => UnityEngine.Debug.isDebugBuild && Keyboard.current != null && !InputGate.IsBlocked;

        public static bool Pressed(Key key) => Active && Keyboard.current[key].wasPressedThisFrame;

        public static bool Held(Key key) => Active && Keyboard.current[key].isPressed;

        public static bool Released(Key key) => Active && Keyboard.current[key].wasReleasedThisFrame;

        public static string Label(Key key) => key switch
        {
            >= Key.Digit1 and <= Key.Digit9 => ((int)(key - Key.Digit1) + 1).ToString(),
            Key.UpArrow or Key.DownArrow or Key.LeftArrow or Key.RightArrow => "방향키",
            _ => key.ToString(),
        };
    }
}
