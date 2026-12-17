using System;
using System.IO;
using UnityEngine;

namespace Remains.Diagnostics
{
    // Read the packaged revision once. Git is never needed on the player's machine.
    public sealed class DevelopmentBuildLabel : MonoBehaviour
    {
        public const string FileName = "remains-revision.txt";
        public static bool IsCommit(string value) =>
            value.Length is 40 or 64 && Array.TrueForAll(value.ToCharArray(), Uri.IsHexDigit);

        private GUIStyle style;
        private GUIContent label;

        private void Awake()
        {
            string path = Path.Combine(Application.streamingAssetsPath, FileName);
            string revision = "";
            try
            {
                revision = File.ReadAllText(path).Trim();
                string hash = revision.EndsWith("*", StringComparison.Ordinal) ? revision[..^1] : revision;
                if (!IsCommit(hash)) throw new InvalidDataException("Нет корректного хеша коммита.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                Debug.LogWarning($"Нет ревизии Git в {path}. Показан только номер сборки Unity. {error.Message}", this);
                revision = "";
            }
            string git = revision.Length == 0 ? "" : "Git " + revision[..9] + (revision.EndsWith("*", StringComparison.Ordinal) ? "*" : "") + "  ";
            string build = Application.buildGUID;
            label = new GUIContent(git + "#" + build[..Math.Min(8,build.Length)]);
            Debug.Log($"Тестовая сборка {label.text} (Git {revision}, Unity GUID {build})");
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            style ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleRight, fontSize = 12, fontStyle = FontStyle.Bold,
                padding = new RectOffset(), normal = { textColor = Color.white }
            };
            var rect = new Rect(Screen.width - 256, Screen.height - 37, 248, 17);
            var previous = GUI.color;
            GUI.color = Color.black;
            GUI.Label(new Rect(rect.x+1,rect.y+1,rect.width,rect.height),label,style);
            GUI.color = Color.white;
            GUI.Label(rect,label,style);
            GUI.color = previous;
        }
    }
}
