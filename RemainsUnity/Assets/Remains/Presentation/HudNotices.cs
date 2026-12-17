namespace Remains.Presentation
{
    // Travel and interaction replies can arrive on either side of the corresponding world tick.
    public sealed class HudNotices
    {
        private string regular,trial;
        private float regularUntil,trialUntil;
        public string Text {get;private set;}

        public void Show(string text,float now)
        {
            regular=text;
            regularUntil=now+8;
            Refresh(now);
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
            if(now>=regularUntil)regular=null;
            if(now>=trialUntil)trial=null;
            Text=string.IsNullOrEmpty(trial) || regular?.StartsWith(trial,System.StringComparison.Ordinal)==true?regular:string.IsNullOrEmpty(regular)?trial:trial+"\n"+regular;
        }
    }
}
