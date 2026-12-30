using LiveSplit.Model;
using System.Drawing;
using System.IO;

namespace LiveSplit.UI.LayoutFactories;

public class StandardLayoutFactory : ILayoutFactory
{
    public ILayout Create(LiveSplitState state)
    {
        using var stream = new MemoryStream(Properties.Resources.DefaultLayout);
        ILayout layout = new XMLLayoutFactory(stream).Create(state);

        layout.X = layout.Y = 100;
        CenturyGothicFix(layout);

        return layout;
    }

    public static void CenturyGothicFix(ILayout layout)
    {
#if LINUX
        // Fonts keep their name even if they are missing, so look for the font itself.
        if (!System.Array.Exists(FontFamily.Families, x => x.Name == "Century Gothic"))
#else
        if (layout.Settings.TimerFont.Name != "Century Gothic")
#endif
        {
            layout.Settings.TimerFont = new Font("Calibri", layout.Settings.TimerFont.Size, FontStyle.Bold, GraphicsUnit.Pixel);
        }
    }
}
