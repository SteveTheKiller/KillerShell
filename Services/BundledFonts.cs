using System;
using System.Collections;
using System.IO;
using System.IO.Packaging;
using System.Reflection;
using System.Resources;
using System.Windows.Media;

namespace KillerShell.Services
{
    /// <summary>
    /// Hands WPF the fonts built into the app once, so it never reopens them.
    /// </summary>
    /// <remarks>
    /// WPF keeps four font faces open and reopens any other as text needs it. Reopening one from the app's resources
    /// adds a stream to a list on that resource (PackagePart._requestedStreams) that nothing closes or empties, and
    /// every reopening walks the whole list. A window whose text changes all day, the Performance page above all, gets
    /// slower for as long as it runs: after four and a half days one list held 7.6 million streams and the window
    /// had no time left for the keyboard.
    ///
    /// FontSource asks its own cache of font bytes before it opens the resource, and an entry marked permanent is never
    /// dropped. There is no public way in, so this uses reflection. If WPF ever changes there, the app draws the same
    /// text the old way and BundledFontsTests fails.
    /// </remarks>
    internal static class BundledFonts
    {
        private const string Folder = "fonts/";

        /// <summary>Call before the first text is measured.</summary>
        internal static void KeepInMemory()
        {
            try
            {
                var cache = typeof(FontFamily).Assembly.GetType("MS.Internal.FontCache.FontSource", throwOnError: true)!
                    .GetField("_resourceCache", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
                var add = cache.GetType().GetMethod("Add")!;

                var assembly = typeof(BundledFonts).Assembly;
                string app = assembly.GetName().Name!;
                using var resources = assembly.GetManifestResourceStream(app + ".g.resources")!;
                using var reader = new ResourceReader(resources);
                for (IDictionaryEnumerator entry = reader.GetEnumerator(); entry.MoveNext();)
                {
                    var name = (string)entry.Key;
                    if (!name.StartsWith(Folder, StringComparison.Ordinal) || !name.EndsWith(".ttf", StringComparison.Ordinal)) continue;

                    byte[] bytes;
                    using (var font = (Stream)entry.Value!)
                    using (var copy = new MemoryStream())
                    {
                        font.CopyTo(copy);
                        bytes = copy.ToArray();
                    }

                    // The font stacks name the folder both ways, and WPF tells addresses apart by case.
                    foreach (string root in new[] { app + ";component/", "" })
                    {
                        var address = new Uri(PackUriHelper.UriSchemePack + "://application:,,,/" + root + "Fonts/" + name.Substring(Folder.Length));
                        lock (cache) add.Invoke(cache, [address, bytes, true]);
                    }
                }
            }
            catch (Exception error) { System.Diagnostics.Debug.WriteLine("BundledFonts: " + error); }
        }
    }
}
