using System;
using System.Collections.Generic;
using System.IO;
using Yozh.Core;

namespace Yozh.Models
{
    /// <summary>Какие модели уже лежат на диске (папка %APPDATA%\Yozh\models).</summary>
    internal static class ModelStore
    {
        public static string PathOf(ModelInfo model)
        {
            return Path.Combine(AppPaths.ModelsDir, model.FileName);
        }

        public static bool IsInstalled(ModelInfo model)
        {
            try
            {
                var file = new FileInfo(PathOf(model));
                return file.Exists && file.Length >= model.MinBytes;
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                return false;
            }
        }

        public static List<ModelInfo> Installed()
        {
            var list = new List<ModelInfo>();
            foreach (ModelInfo model in ModelCatalog.All)
                if (IsInstalled(model)) list.Add(model);
            return list;
        }

        public static List<ModelInfo> NotInstalled()
        {
            var list = new List<ModelInfo>();
            foreach (ModelInfo model in ModelCatalog.All)
                if (!IsInstalled(model)) list.Add(model);
            return list;
        }
    }
}
