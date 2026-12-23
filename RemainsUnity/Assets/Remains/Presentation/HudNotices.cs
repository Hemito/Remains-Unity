namespace Remains.Presentation
{
    // Travel and interaction replies can arrive on either side of the corresponding world tick.
    public sealed class HudNotices
    {
        private string regular,trial;
        private bool lesson;
        private float regularUntil,trialUntil;
        public string Text {get;private set;}

        private string supplyWorld;
        private int supplyNumber;

        internal bool NewDelivery(Domain.WorldState world)
        {
            int number=world?.campaign?.vendorRefills??0;
            bool increased=supplyWorld!=null && supplyWorld==world?.worldId && number>supplyNumber;
            supplyWorld=world?.campaign==null?null:world.worldId;
            supplyNumber=number;
            return increased;
        }

        public void Show(string text,float now)
        {
            lesson=false;
            regular=text;
            regularUntil=now+8;
            Refresh(now);
        }

        internal void ShowLesson(string text,float now)
        {
            Show(text,now);
            lesson=true;
        }

        internal bool DismissLesson(float now)
        {
            if(!lesson)return false;
            lesson=false;
            regular=null;
            Refresh(now);
            return true;
        }

        public void ShowTrial(string text,float now)
        {
            trial=text;
            trialUntil=now+8;
            Refresh(now);
        }

        public bool Expire(float now)
        {
            if((regular==null || now<regularUntil) && (trial==null || now<trialUntil))return false;
            Refresh(now);
            return true;
        }

        private void Refresh(float now)
        {
            if(now>=regularUntil){regular=null;lesson=false;}
            if(now>=trialUntil)trial=null;
            Text=string.IsNullOrEmpty(trial) || regular?.StartsWith(trial,System.StringComparison.Ordinal)==true?regular:string.IsNullOrEmpty(regular)?trial:trial+"\n"+regular;
        }
    }
}
