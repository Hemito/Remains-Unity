using System;
using Remains.Content;
using Remains.Domain;
using Remains.Gameplay;
using Remains.Serialization;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Remains.Editor
{
    public static class SatsChecks
    {
        public static void RunBatch()
        {
            WeaponCatalog.Load();
            var catalog=ProgressionCatalog.Original;
            var p=new CharacterProgression {experience=1000000,perkPoints=3};
            foreach(string skill in catalog.SkillIds) p.skills[skill]=catalog.MaxSkillPoints(skill);
            var actor=new ActorState {id="user",connected=true,player=true,progression=p};
            Check(KeyboardBindings.Defaults.KeyFor(PlayerBinding.Sats)==Key.None,"З.П.С. временно отключена");
            Check(SatsPoints.Available(actor)==75,"начальный запас");
            Check(catalog.PlanPrice(p,"pistol",out float price,out int count) && price>0 && count>0,"цена");
            Check(catalog.BuyPerk(p,"mathlogic") && catalog.BuyPerk(p,"action") && catalog.BuyPerk(p,"pistol"),"покупка");
            Check(SatsPoints.Available(actor)==100 && catalog.PlanPrice(p,"pistol",out float reduced,out _) &&
                Mathf.Approximately(reduced,price*.85f*.75f),"бонусы");
            actor.actionPoints=12;
            SatsPoints.Advance(actor,1,true);
            Check(actor.actionPoints==12,"резерв");
            SatsPoints.Advance(actor,1,false);
            Check(StateJson.Copy(actor).actionPoints==15,"восстановление");
            var target=new SatsTarget {id="absent"};
            Check(!target.Resolve(new WorldState(),actor,null,5,out _) && actor.actionPoints==15,"цель исчезла");
            Anatomy.Load();
            var hidden=new ActorState {id="blocked",player=true,connected=true,x=4};
            var visible=new ActorState {id="clear",player=true,connected=true,x=-4};
            var world=new WorldState {actors={actor,hidden,visible}};
            var room=new RoomLayout {platforms=new[]{new RoomSurface {x=2,y=-1,width=.4f,height=4}}};
            var plan=new[]{SatsTarget.Pick(world,actor,InventorySource.BodyBounds(hidden).center),
                SatsTarget.Pick(world,actor,InventorySource.BodyBounds(visible).center)};
            Check(plan[0].id=="blocked" && plan[1].id=="clear" &&
                SatsTarget.FirstAvailable(plan,world,actor,room,10,out var point)==1 && point.x<0 &&
                actor.actionPoints==15,"пропуск закрытой цели без расхода");
            visible.lifecycleSequence++;
            Check(SatsTarget.FirstAvailable(plan,world,actor,room,10,out _)==-1,"новая жизнь цели");
            Debug.Log("Sats PASS");
        }
        private static void Check(bool success,string context)
        {
            if(!success) throw new InvalidOperationException("Проверка SATS: "+context);
        }
    }
}
