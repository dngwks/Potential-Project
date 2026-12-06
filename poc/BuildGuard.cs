using System;
using System.IO;
using System.Security.Cryptography;

namespace PotentialProject.G1
{
    internal static class BuildGuard
    {
        public static void VerifyBuild(string root)
        {
            var manifest = File.ReadAllText(Path.Combine(root, "..", "..", "appmanifest_4530370.acf"));
            if (!System.Text.RegularExpressions.Regex.IsMatch(manifest, "\"buildid\"\\s+\"26797085\""))
                throw new InvalidOperationException("unsupported_steam_build");

            Verify(root, "fm_Data/Plugins/x86_64/game_plugin.dll", "987DD99CFA1FF45911CA5ED156D2FE46CC0E475BE92EFBF674A5BA35FE38E804");
            Verify(root, "GameAssembly.dll", "8B5707A924A6C8CB493CD67BC620BE25A456AE5DC6B6F313F3F1D4F70FDEB552");
            Verify(root, "BepInEx/interop/FM.UI.dll", "7048BE21A1031BA5697D9289FB60FF5701F7EE0FAD845130B5EFF1426367FD6F");
            Verify(root, "BepInEx/interop/SI.Bindable.dll", "1897F3E197F2848BA064F3BF70F36C32000FF04CCAAD837972654EDF80FDCC51");
            Verify(root, "BepInEx/interop/SI.Core.dll", "7ADF83E9974DE9C7DBF4B6BEA6266006450CC820EF4D97D10A870AE074A8E9A2");
            Verify(root, "BepInEx/interop/SI.Interop.dll", "155B810646F285368BCDF9CE6C112B2CCA7913EF8F59D7DE9AA48A8F919FC1C0");
            Verify(root, "BepInEx/interop/FM.GamePlugin.dll", "B5E63DAB638DBE1F901E76C3E2D1C40E054673E91BDF5BE5C1A3F8D4B873FEBD");
            if (File.ReadAllText(Path.Combine(root, "BepInEx/interop/assembly-hash.txt")).Trim() !=
                "847d56bc0ac698901973d42a1fd35934")
                throw new InvalidOperationException("unsupported_interop_fingerprint");
        }

        private static void Verify(string root, string path, string expected)
        {
            using (var file = File.OpenRead(Path.Combine(root, path)))
            using (var sha = SHA256.Create())
            {
                string hash = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
                if (hash != expected) throw new InvalidOperationException("unsupported_hash:" + path);
            }
        }
    }
}
