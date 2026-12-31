namespace StashUtility
{
    using ImGuiNET;
    using System;
    using System.Numerics;

    public sealed partial class StashUtilityCore
    {
        private static readonly Vector4 ColCardBg = new(0.14f, 0.15f, 0.19f, 1.0f);
        private static readonly Vector4 ColAccent = new(0.36f, 0.55f, 0.94f, 1.0f);
        private static readonly Vector4 ColSuccess = new(0.35f, 0.85f, 0.48f, 1.0f);
        private static readonly Vector4 ColDanger = new(0.90f, 0.36f, 0.36f, 1.0f);
        private static readonly Vector4 ColGold = new(1.00f, 0.80f, 0.30f, 1.0f);
        private static readonly Vector4 ColMuted = new(0.65f, 0.68f, 0.75f, 1.0f);
        private static readonly Vector4 ColPrefix = new(0.45f, 0.78f, 1.00f, 1.0f);
        private static readonly Vector4 ColSuffix = new(1.00f, 0.78f, 0.35f, 1.0f);

        private static void BeginCard(string id)
        {
            ImGui.PushStyleColor(ImGuiCol.ChildBg, ColCardBg);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(14f, 10f));
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8f, 8f));
            ImGui.BeginChild(id, new Vector2(0, 0), ImGuiChildFlags.Borders | ImGuiChildFlags.AutoResizeY);
        }

        private static void EndCard()
        {
            ImGui.EndChild();
            ImGui.PopStyleVar(2);
            ImGui.PopStyleColor();
            ImGui.Spacing();
        }

        private static float GetStatusChipWidth(string label, string state)
        {
            return ImGui.CalcTextSize($"{label}: {state}").X + 16f;
        }

        private static void DrawStatusChip(string label, string state, bool active)
        {
            string text = $"{label}: {state}";
            var textSize = ImGui.CalcTextSize(text);
            float padX = 8f;
            float padY = 3f;
            var boxSize = new Vector2(textSize.X + padX * 2f, textSize.Y + padY * 2f);

            var pos = ImGui.GetCursorScreenPos();
            var dl = ImGui.GetWindowDrawList();

            uint bgCol = active
                ? ImGui.ColorConvertFloat4ToU32(new Vector4(0.14f, 0.28f, 0.19f, 0.90f))
                : ImGui.ColorConvertFloat4ToU32(new Vector4(0.16f, 0.17f, 0.22f, 0.90f));
            uint borderCol = active
                ? ImGui.ColorConvertFloat4ToU32(new Vector4(0.35f, 0.78f, 0.45f, 0.65f))
                : ImGui.ColorConvertFloat4ToU32(new Vector4(0.28f, 0.30f, 0.38f, 0.55f));
            uint textCol = ImGui.ColorConvertFloat4ToU32(active ? ColSuccess : ColMuted);

            dl.AddRectFilled(pos, pos + boxSize, bgCol, 4f);
            dl.AddRect(pos, pos + boxSize, borderCol, 4f);
            dl.AddText(pos + new Vector2(padX, padY), textCol, text);

            ImGui.Dummy(boxSize);
        }

        private static bool DrawCompactColorPicker(string label, ref Vector4 color)
        {
            return ImGui.ColorEdit4(label, ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaPreviewHalf);
        }

        private static float GetResponsiveWidth(float reservedRight, float minWidth = 100f, float maxWidth = 360f)
        {
            return Math.Clamp(ImGui.GetContentRegionAvail().X - reservedRight, minWidth, maxWidth);
        }
    }
}
