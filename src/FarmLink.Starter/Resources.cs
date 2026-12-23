using System;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace FarmLink.Starter;

/// <summary>The pictures, the font and the settings files inside this program.</summary>
internal static class Resources
{
    private static readonly PrivateFontCollection Fonts = new();

    public static Stream Open(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);

    public static string Text(string name)
    {
        using StreamReader reader = new(Open(name));
        return reader.ReadToEnd().Replace("\r\n", "\n");
    }

    public static Bitmap Picture(string name)
    {
        using Stream stream = Open(name);
        using Bitmap file = new(stream);
        return new Bitmap(file); // a copy that doesn't need the stream any more
    }

    /// <summary>FarmLink's pixel font. It's sharp when the size is a multiple of 10.</summary>
    public static Font PixelFont(int size, FontStyle style = FontStyle.Regular)
    {
        if (Fonts.Families.Length == 0)
        {
            foreach (string name in new[] { "farmlink.ttf", "farmlink-bold.ttf" })
            {
                using MemoryStream file = new();
                using (Stream font = Open(name))
                    font.CopyTo(file);
                IntPtr memory = Marshal.AllocCoTaskMem((int)file.Length); // Windows reads from it as long as the program runs
                Marshal.Copy(file.ToArray(), 0, memory, (int)file.Length);
                Fonts.AddMemoryFont(memory, (int)file.Length);
            }
        }
        return new Font(Fonts.Families[0], size, style, GraphicsUnit.Pixel);
    }
}
