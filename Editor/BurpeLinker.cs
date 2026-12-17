// SPDX-License-Identifier: Apache-2.0
using System.IO;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.PackageManager;
using UnityEditor.UnityLinker;

namespace ByKush.BURPE.Editor
{
    internal sealed class BurpeLinker : IUnityLinkerProcessor
    {
        public int callbackOrder => 0;

        public string GenerateAdditionalLinkXmlFile(BuildReport report, UnityLinkerBuildPipelineData data)
        {
            var package = PackageInfo.FindForAssembly(typeof(BurpeReflectionsFeature).Assembly);
            return package == null ? null : Path.Combine(package.resolvedPath, "Runtime", "link.xml");
        }
    }
}
