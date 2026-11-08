namespace KeepWidget;

/// <summary>Dark menus to match the widgets. WinForms only draws light ones out of the box.</summary>
static class Menus
{
    static readonly Color Back = Color.FromArgb(45, 46, 48), Hover = Color.FromArgb(60, 64, 67),
        Line = Color.FromArgb(95, 99, 104), Accent = Color.FromArgb(138, 180, 248);

    public static void MakeDark(ContextMenuStrip menu)
    {
        menu.Renderer = new ToolStripProfessionalRenderer(new Colors()) { RoundedEdges = false };
        menu.ForeColor = Color.FromArgb(232, 234, 237);
    }

    sealed class Colors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Back;
        public override Color ImageMarginGradientBegin => Back;
        public override Color ImageMarginGradientMiddle => Back;
        public override Color ImageMarginGradientEnd => Back;
        public override Color MenuBorder => Line;
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
        public override Color SeparatorDark => Line;
        public override Color SeparatorLight => Back;
        public override Color CheckBackground => Accent;
        public override Color CheckSelectedBackground => Accent;
        public override Color CheckPressedBackground => Accent;
    }
}
