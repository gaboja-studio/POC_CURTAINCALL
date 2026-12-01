using UnityEditor;
namespace CurtainCall.WaitingRoom.Pursuit.Editor
{
    /// <summary>Reapply the current art without regenerating existing motion clips.</summary>
    public static class PursuitAppearanceBuilder
    {
        [MenuItem("Curtain Call/제작·유지보수/추격자/Build reclaimed troupe appearance")]
        public static void Build() => PursuitTroupeV7Importer.Build();
    }
}
