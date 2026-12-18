#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Remains.Content;
using Remains.Presentation;
using UnityEngine;

namespace Remains.Runtime
{
    internal static class WindowsPreferences
    {
        const string Imported="Remains.CompanyImported.v1";
        internal const string RegistryPrefix=
#if UNITY_EDITOR
            @"Software\Unity\UnityEditor\";
#else
            @"Software\";
#endif
        static string LegacyKey=>RegistryPrefix+ProjectStorage.LegacyCompany+"\\"+
#if UNITY_EDITOR
            Application.productName;
#else
            ProjectStorage.DataFolderName;
#endif

        public static void Import()
        {
            if(PlayerPrefs.HasKey(Imported))return;
            CopyPreference(LegacyKey,GameLocalization.Preference,true);
            CopyPreference(LegacyKey,CameraZoom.Key,false);
            CopyPreference(LegacyKey,EnvironmentGraphics.Preference,false);
#if !UNITY_EDITOR
            RestoreWindow();
#endif
            PlayerPrefs.SetInt(Imported,1);
            PlayerPrefs.Save();
        }

        internal static void CopyPreference(string path,string key,bool text)
        {
            if(PlayerPrefs.HasKey(key))return;
            var value=Read(path,key);
            if(value==null)return;
            if(text && value is string s)PlayerPrefs.SetString(key,s);
            else if(!text && value is int i)PlayerPrefs.SetInt(key,i);
            else Debug.LogWarning($"Пропущен параметр {path}\\{key}: неверный тип {value.GetType().Name}.");
        }

        static void RestoreWindow()
        {
            // Explicit launcher arguments win over the old player's display settings.
            if(Array.Exists(Environment.GetCommandLineArgs(),a=>a.StartsWith("-screen-",StringComparison.OrdinalIgnoreCase) ||
                a.Equals("-window-mode",StringComparison.OrdinalIgnoreCase)))return;
            if(Read(LegacyKey,"Screenmanager Fullscreen mode") is not int mode)return;
            if(!Enum.IsDefined(typeof(FullScreenMode),mode))
            {
                Debug.LogWarning($"Неизвестный режим окна {mode} в {LegacyKey}, настройки экрана не перенесены.");
                return;
            }
            if(Read(LegacyKey,"Screenmanager Resolution Width") is int w && w>0 &&
               Read(LegacyKey,"Screenmanager Resolution Height") is int h && h>0)
                Screen.SetResolution(w,h,(FullScreenMode)mode);
            else Screen.fullScreenMode=(FullScreenMode)mode;
        }

        // Win32 registry APIs are available in the Windows player without the Editor's Registry assembly.
        [DllImport("advapi32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int RegGetValueW(IntPtr root,string path,string name,uint flags,out uint type,[Out] byte[] bytes,ref uint size);

        internal static object Read(string path,string key)
        {
            uint hash=5381;
            foreach(char ch in key)hash=unchecked(hash*33)^ch;
            string name=key+"_h"+hash.ToString(System.Globalization.CultureInfo.InvariantCulture);
            byte[] data=new byte[1024];
            uint size=(uint)data.Length;
            int result=RegGetValueW(new IntPtr(unchecked((int)0x80000001)),path,name,0x1a,out uint type,data,ref size);
            if(result==2 || result==3)return null;
            if(result!=0)throw new InvalidOperationException($"Не удалось прочитать {path}\\{name}.",new Win32Exception(result));
            return type switch
            {
                4 when size==4=>BitConverter.ToInt32(data,0),
                3=>Encoding.UTF8.GetString(data,0,(int)size).TrimEnd('\0'),
                1=>Encoding.Unicode.GetString(data,0,(int)size).TrimEnd('\0'),
                _=>throw new InvalidOperationException($"Неверный формат настройки {path}\\{name}: {type}, {size} байт.")
            };
        }
    }
}
#endif
