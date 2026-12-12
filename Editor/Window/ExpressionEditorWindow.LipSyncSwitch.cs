namespace Samon.FacialExpressionEditor.Editor
{
    internal partial class ExpressionEditorWindow
    {
        private void DrawLipSyncSwitch()
        {
            LipSyncSettingsGUI.Draw(_avatar, AvatarRoot);
            DrawVisemePicker();
        }
    }
}
