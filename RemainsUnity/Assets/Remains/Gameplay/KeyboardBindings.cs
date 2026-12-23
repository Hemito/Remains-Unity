using System;
using Remains.Content;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Remains.Persistence;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Remains.Gameplay
{
    public enum PlayerBinding
    {
        Left,Right,Up,Down,Jump,Sprint,Inventory,Menu,Reload,Interact,Telekinesis,Grenade,Heal,Strike,
        Slot1,Slot2,Slot3,Slot4,Slot5,Slot6,Slot7,Slot8,Slot9,Slot0,SlotMinus,SlotEquals,Dash,Sats,Teleport,TossHeld,Graphics,
            PipItems,PipStatus,PipSkills,PipHealth,PipMap,PipQuests,PreviousItem,NextItem,UseItem,ManaPotion,QuickUnlock,LookAhead,CycleZoom,FullScreen,Careful,Defend
    }

    public sealed class KeyboardBindings
    {
        private static readonly (Key key,Func<string> action)[] definitions=
        {
            (Key.A,()=>GameLocalization.Ui("source.KeyboardBindings.b7d9d6924d7583bf")),
            (Key.D,()=>GameLocalization.Ui("source.KeyboardBindings.98a3f37e1558e5d7")),
            (Key.W,()=>GameLocalization.Ui("source.KeyboardBindings.13973caa31e8e362")),
            (Key.S,()=>GameLocalization.Ui("source.KeyboardBindings.4631754738e7175e")),
            (Key.Space,()=>GameLocalization.Ui("source.KeyboardBindings.5b1b5a05b2d4f568")),
            (Key.LeftShift,()=>GameLocalization.Ui("source.KeyboardBindings.f3758fc6f971587f")),
            (Key.Tab,()=>GameLocalization.Original("key:keyPip[0]/n[0]")),
            (Key.Escape,()=>GameLocalization.Ui("source.KeyboardBindings.72bc78b12a6cb391")),
            (Key.R,()=>GameLocalization.Ui("source.KeyboardBindings.38a1907ceacc134c")),
            (Key.E,()=>GameLocalization.Ui("source.KeyboardBindings.a7a7c218126169bd")),
            (Key.Q,()=>GameLocalization.Ui("source.KeyboardBindings.6bb5d2c7d65ad8f5")),
            (Key.G,()=>GameLocalization.Ui("source.KeyboardBindings.1d2006afc3e40470")),
            (Key.H,()=>GameLocalization.Ui("source.KeyboardBindings.f9a8b05f19b36d31")),
            (Key.F,()=>GameLocalization.Ui("source.KeyboardBindings.fa6e9746466df689")),
            (Key.Digit1,()=>GameLocalization.Ui("source.KeyboardBindings.25ab204b14416ac8")),
            (Key.Digit2,()=>GameLocalization.Ui("source.KeyboardBindings.9c213364fd1e189e")),
            (Key.Digit3,()=>GameLocalization.Ui("source.KeyboardBindings.826f5466634835c4")),
            (Key.Digit4,()=>GameLocalization.Ui("source.KeyboardBindings.5ab5ee84cdf358c0")),
            (Key.Digit5,()=>GameLocalization.Ui("source.KeyboardBindings.b79db45439cc35e1")),
            (Key.Digit6,()=>GameLocalization.Ui("source.KeyboardBindings.42dad65a9e585352")),
            (Key.Digit7,()=>GameLocalization.Ui("source.KeyboardBindings.614133cd1fb891fa")),
            (Key.Digit8,()=>GameLocalization.Ui("source.KeyboardBindings.1a644bc1ff59f552")),
            (Key.Digit9,()=>GameLocalization.Ui("source.KeyboardBindings.65c481b72964a0c3")),
            (Key.Digit0,()=>GameLocalization.Ui("source.KeyboardBindings.6a78727bdf2d622e")),
            (Key.Minus,()=>GameLocalization.Ui("source.KeyboardBindings.58bb9d13ae17570c")),
            (Key.Equals,()=>GameLocalization.Ui("source.KeyboardBindings.d4db0d69cf65e5f0")),
            (Key.None,()=>GameLocalization.Original("key:keyDash[0]/n[0]")),
            (Key.V,()=>GameLocalization.Original("key:keySats[0]/n[0]")),
            (Key.T,()=>GameLocalization.Original("eff:spell_port[0]/n[0]")),
            (Key.None,()=>GameLocalization.Ui("ui.controls.toss")),
            (Key.F5,()=>GameLocalization.Ui("ui.graphics.switch")),
            (Key.I,()=>GameLocalization.Original("key:keyInvent[0]/n[0]")),
            (Key.O,()=>GameLocalization.Original("key:keyStatus[0]/n[0]")),
            (Key.K,()=>GameLocalization.Original("key:keySkills[0]/n[0]")),
            (Key.L,()=>GameLocalization.Original("key:keyMed[0]/n[0]")),
            (Key.M,()=>GameLocalization.Original("key:keyMap[0]/n[0]")),
            (Key.J,()=>GameLocalization.Original("key:keyQuest[0]/n[0]")),
            (Key.LeftBracket,()=>GameLocalization.Original("key:keyItemPrev[0]/n[0]")),
            (Key.RightBracket,()=>GameLocalization.Original("key:keyItemNext[0]/n[0]")),
            (Key.P,()=>GameLocalization.Original("key:keyItem[0]/n[0]")),
            (Key.B,()=>GameLocalization.Original("key:keyMana[0]/n[0]")),
            (Key.Y,()=>GameLocalization.Original("key:keyCrack[0]/n[0]")),
            (Key.Semicolon,()=>GameLocalization.Original("key:keyLook[0]/n[0]")),
            (Key.Quote,()=>GameLocalization.Original("key:keyZoom[0]/n[0]")),
            (Key.Enter,()=>GameLocalization.Original("key:keyFull[0]/n[0]")),
            (Key.LeftCtrl,()=>GameLocalization.Ui("controls/careful")),
            (Key.C,()=>GameLocalization.Original("key:keyDef[0]/n[0]"))
        };
        public static readonly KeyboardBindings Defaults=new(new Key[definitions.Length]);
        public static int Count=>definitions.Length;
        private readonly Key[] keys;
        private KeyboardBindings(Key[] keys)
        {
            this.keys=keys;
        }
        public static string ActionName(PlayerBinding action)=>definitions[(int)action].action();
        public static bool Optional(PlayerBinding action)=>action is PlayerBinding.Dash or PlayerBinding.TossHeld;
        public static bool IsShortcut(PlayerBinding action)=>action is >=PlayerBinding.Slot1 and <=PlayerBinding.SlotEquals;
        public static PlayerBinding Shortcut(int index)=>(PlayerBinding)((int)PlayerBinding.Slot1+index);
        // Keep the stored SATS override for a future redesign, without reserving a live key.
        public static bool Available(PlayerBinding action)=>action!=PlayerBinding.Sats;
        public Key KeyFor(PlayerBinding action)=>!Available(action)?Key.None:keys[(int)action]==Key.None?definitions[(int)action].key:keys[(int)action];
        private Key Alternate(PlayerBinding action)=>action switch
        {
            PlayerBinding.Sprint when KeyFor(action)==Key.LeftShift=>Key.RightShift,
            PlayerBinding.Menu when KeyFor(action)!=Key.Escape=>Key.Escape,
            _=>Key.None
        };
        public bool Pressed(Keyboard keyboard,PlayerBinding action)
        {
            if(keyboard==null) return false;
            var primary=KeyFor(action);
            var alternate=Alternate(action);
            return primary!=Key.None && keyboard[primary].wasPressedThisFrame || alternate!=Key.None && keyboard[alternate].wasPressedThisFrame;
        }
        public bool Held(Keyboard keyboard,PlayerBinding action)
        {
            if(keyboard==null) return false;
            var primary=KeyFor(action);
            var alternate=Alternate(action);
            return primary!=Key.None && keyboard[primary].isPressed || alternate!=Key.None && keyboard[alternate].isPressed;
        }
        public string Label(PlayerBinding action)=>action==PlayerBinding.Sprint && KeyFor(action)==Key.LeftShift?"Shift":KeyLabel(KeyFor(action));
        // Standard physical key legends for the narrow shortcut bar. The settings
        // panel keeps the full localized labels, including left and right modifiers.
        public static string Keycap(Key key)=>key switch
        {
            Key.LeftShift=>"LShift",Key.RightShift=>"RShift",Key.LeftCtrl=>"LCtrl",Key.RightCtrl=>"RCtrl",
            Key.LeftAlt=>"LAlt",Key.RightAlt=>"RAlt",Key.LeftMeta=>"LWin",Key.RightMeta=>"RWin",
            Key.ContextMenu=>"Menu",Key.Backspace=>"Bksp",Key.PageUp=>"PgUp",Key.PageDown=>"PgDn",
            Key.CapsLock=>"Caps",Key.PrintScreen=>"PrtSc",Key.ScrollLock=>"ScrLk",Key.NumLock=>"NumLk",
            Key.NumpadEnter=>"NumEnt",Key.NumpadDivide=>"Num/",Key.NumpadMultiply=>"Num*",
            Key.NumpadPlus=>"Num+",Key.NumpadMinus=>"Num-",Key.NumpadPeriod=>"Num.",Key.NumpadEquals=>"Num=",
            >=Key.Numpad0 and <=Key.Numpad9=>"Num"+(int)(key-Key.Numpad0),
            _=>KeyLabel(key)
        };
        private static string KeyLabel(Key key)=>key switch
        {
            Key.Space=>GameLocalization.Ui("source.KeyboardBindings.b3e093ff59e95b0c"),
            Key.Escape=>"Esc",
            Key.LeftShift=>GameLocalization.Ui("source.KeyboardBindings.d4746b33c0eb5096"),
            Key.RightShift=>GameLocalization.Ui("source.KeyboardBindings.3e881abdc56e0bc0"),
            Key.LeftCtrl=>GameLocalization.Ui("source.KeyboardBindings.97d686960c33f7ac"),
            Key.RightCtrl=>GameLocalization.Ui("source.KeyboardBindings.53810ea6722180b8"),
            Key.LeftAlt=>GameLocalization.Ui("source.KeyboardBindings.01d54a35402bf8ba"),
            Key.RightAlt=>GameLocalization.Ui("source.KeyboardBindings.647fdf726e2c1465"),
            Key.UpArrow=>"↑",Key.DownArrow=>"↓",Key.LeftArrow=>"←",Key.RightArrow=>"→",
            Key.None=>"—",
            Key.Minus=>"-",Key.Equals=>"=",Key.Backquote=>"`",Key.LeftBracket=>"[",Key.RightBracket=>"]",
            Key.Semicolon=>";",Key.Enter=>"Enter",Key.Quote=>"'",Key.Comma=>",",Key.Period=>".",Key.Slash=>"/",Key.Backslash=>"\\",
            >=Key.Digit1 and <=Key.Digit0=>((int)(key-Key.Digit1+1)%10).ToString(),
            _=>key.ToString()
        };
        public bool TryAssign(PlayerBinding action,Key key,out KeyboardBindings result,out string error)
        {
            result=this;
            if(!Available(action) || !(key==Key.None && Optional(action)) && (key<=Key.None || key>=Key.IMESelected || !Enum.IsDefined(typeof(Key),key)))
            {error=GameLocalization.Ui("source.KeyboardBindings.4c756198bb339631");return false;}
            var edited=(Key[])keys.Clone();
            edited[(int)action]=key;
            var candidate=new KeyboardBindings(edited);
            error=candidate.Conflict(action);
            if(error!=null) return false;
            result=candidate;return true;
        }
        private string Conflict(PlayerBinding action)
        {
            var key=KeyFor(action);var alternate=Alternate(action);
            if(key==Key.None) return null;
            for(int i=0;i<Count;i++)
            {
                var other=(PlayerBinding)i;
                if(other==action) continue;
                if(key==KeyFor(other) || key==Alternate(other) || alternate!=Key.None && alternate==KeyFor(other))
                    return GameLocalization.Ui("source.KeyboardBindings.5afb602878b40a4d",
                        KeyLabel(key==KeyFor(other) || key==Alternate(other)?key:alternate),ActionName(other));
            }
            return null;
        }
        // Old profiles store overrides only. Never move an explicit key to add a new default.
        private void ReserveNewAction(PlayerBinding action,Dictionary<PlayerBinding,Key> overrides,List<PlayerBinding> moved)
        {
            if(overrides.ContainsKey(action)) return;
            var occupied=new HashSet<Key>();
            for(int i=0;i<Count;i++)
            {
                var other=(PlayerBinding)i;
                if(other==action) continue;
                occupied.Add(KeyFor(other));
                occupied.Add(Alternate(other));
            }
            if(!occupied.Contains(KeyFor(action))) return;
            var replacement=action switch {PlayerBinding.Graphics=>Key.F6,PlayerBinding.Careful=>Key.RightCtrl,_=>Key.Y};
            if(occupied.Contains(replacement))
            {
                replacement=Key.A;
                while(replacement<=Key.Z && occupied.Contains(replacement)) replacement++;
                if(replacement>Key.Z)
                {
                    replacement=Key.Digit1;
                    while(replacement<=Key.Digit0 && occupied.Contains(replacement)) replacement++;
                    if(replacement>Key.Digit0)
                    {
                        replacement=Key.F1;
                        while(replacement<=Key.F12 && occupied.Contains(replacement)) replacement++;
                        if(replacement>Key.F12)throw new InvalidDataException($"Нет свободной клавиши для {action}.");
                    }
                }
            }
            keys[(int)action]=replacement;
            moved.Add(action);
        }

        internal static KeyboardBindings FromOverrides(Dictionary<PlayerBinding,Key> overrides,List<PlayerBinding> moved)
        {
            if(overrides==null) throw new InvalidDataException("Файл назначений пуст.");
            var values=new Key[Count];
            foreach(var (action,key) in overrides)
            {
                if((int)action<0 || (int)action>=Count || key<=Key.None || key>=Key.IMESelected || !Enum.IsDefined(typeof(Key),key))
                    throw new InvalidDataException($"Неизвестное назначение {action} = {key}.");
                values[(int)action]=key;
            }
            var bindings=new KeyboardBindings(values);
            bindings.ReserveNewAction(PlayerBinding.Teleport,overrides,moved);
            bindings.ReserveNewAction(PlayerBinding.Graphics,overrides,moved);
            for(int i=(int)PlayerBinding.PipItems;i<Count;i++)
                bindings.ReserveNewAction((PlayerBinding)i,overrides,moved);
            for(int i=0;i<Count;i++)
                if(bindings.Conflict((PlayerBinding)i) is string error) throw new InvalidDataException(error);
            return bindings;
        }
        internal Dictionary<PlayerBinding,Key> Overrides()
        {
            var result=new Dictionary<PlayerBinding,Key>();
            for(int i=0;i<Count;i++)
                if(keys[i]!=Key.None && keys[i]!=definitions[i].key) result.Add((PlayerBinding)i,keys[i]);
            return result;
        }
        public PlayerCommand Read(Keyboard keyboard,bool suit=false)
        {
            if(keyboard==null) return default;
            bool sprint=Held(keyboard,PlayerBinding.Sprint);
            bool left=Held(keyboard,PlayerBinding.Left),right=Held(keyboard,PlayerBinding.Right);
            PipShortcut page=PipShortcut.None;
            for(var action=PlayerBinding.PipItems;action<=PlayerBinding.PipQuests;action++)
                if(Pressed(keyboard,action)){page=(PipShortcut)(1+(int)action-(int)PlayerBinding.PipItems);break;}
            return new PlayerCommand
            {
                movement=new Vector2((right?1:0)-(left?1:0),
                    (Held(keyboard,PlayerBinding.Up)?1:0)-(Held(keyboard,PlayerBinding.Down)?1:0)),
                jump=Pressed(keyboard,PlayerBinding.Jump),jumpHeld=Held(keyboard,PlayerBinding.Jump),sprint=sprint,dash=Pressed(keyboard,PlayerBinding.Dash),teleport=Held(keyboard,PlayerBinding.Teleport),careful=Held(keyboard,PlayerBinding.Careful),
                defend=suit && Pressed(keyboard,PlayerBinding.Defend),
                pip=page,lookAhead=Held(keyboard,PlayerBinding.LookAhead),cycleZoom=Pressed(keyboard,PlayerBinding.CycleZoom),
                fullScreen=Pressed(keyboard,PlayerBinding.FullScreen) && !keyboard.leftAltKey.isPressed && !keyboard.rightAltKey.isPressed,
                quickUnlock=Pressed(keyboard,PlayerBinding.QuickUnlock),manaPotion=Pressed(keyboard,PlayerBinding.ManaPotion),
                useItem=Pressed(keyboard,PlayerBinding.UseItem),
                itemStep=(Pressed(keyboard,PlayerBinding.NextItem)?1:0)-(Pressed(keyboard,PlayerBinding.PreviousItem)?1:0),
                inventory=Pressed(keyboard,PlayerBinding.Inventory),menu=Pressed(keyboard,PlayerBinding.Menu),
                reload=Pressed(keyboard,PlayerBinding.Reload),interact=Pressed(keyboard,PlayerBinding.Interact),
                revive=Held(keyboard,PlayerBinding.Interact),telekinesis=Held(keyboard,PlayerBinding.Telekinesis),
                grenade=Pressed(keyboard,PlayerBinding.Grenade),heal=Pressed(keyboard,PlayerBinding.Heal),strike=(suit || !left && !right) && Pressed(keyboard,PlayerBinding.Strike),
                weaponShortcut=ItemShortcutInput.Pressed(keyboard,this),shortcutWholeStack=sprint,throwWholeStack=sprint,tossHeld=Pressed(keyboard,PlayerBinding.TossHeld)
            };
        }
    }

    // Per local save directory. The slot IDs in the networked inventory stay independent of physical keys.
    public sealed class InputPreferences
    {
        private readonly string path;
        public KeyboardBindings Current {get;private set;}=KeyboardBindings.Defaults;
        private bool loadFailed;
        private readonly List<PlayerBinding> moved=new();
        public string LoadWarning=>loadFailed?GameLocalization.Ui("source.KeyboardBindings.5a64bf0f8f10d3ea"):(moved.Count==0?null:string.Join(" · ",moved.ConvertAll(action=>
            $"{KeyboardBindings.ActionName(action)} {KeyboardBindings.Defaults.Label(action)} → {Current.Label(action)}")));
        public event Action Changed;
        public InputPreferences(string path)
        {
            this.path=path;
            if(path==null || !File.Exists(path)) return;
            try
            {
                Current=KeyboardBindings.FromOverrides(JsonConvert.DeserializeObject<Dictionary<PlayerBinding,Key>>(File.ReadAllText(path)),moved);
                if(moved.Count!=0) Debug.LogWarning($"Управление: заняты стандартные клавиши новых действий. {path} · {LoadWarning}");
            }
            catch(Exception error) when(error is InvalidDataException or IOException or UnauthorizedAccessException or JsonException)
            {
                moved.Clear();
                loadFailed=true;
                Debug.LogWarning($"{LoadWarning} {path} · {error.Message}");
            }
        }
        public void Save(KeyboardBindings value)
        {
            if(value==null) throw new ArgumentNullException(nameof(value));
            if(path!=null) AtomicSaveFile.Write(path,JsonConvert.SerializeObject(value.Overrides(),Formatting.Indented,new StringEnumConverter()));
            Current=value;loadFailed=false;moved.Clear();Changed?.Invoke();
        }
    }
}
