namespace AlphaCam;

// Keep compositing local to the settings cards. The live camera never uses it.
internal sealed class SettingsPages:Panel {
    protected override CreateParams CreateParams {
        get {
            var p=base.CreateParams;
            p.ExStyle|=0x02000000; // WS_EX_COMPOSITED also buffers native sliders and selectors.
            return p;
        }
    }
    public SettingsPage? ActivePage {get;private set;}

    public void SelectPage(SettingsPage next){
        if(ActivePage==next)return;
        next.Prepare();
        next.RefreshValues();
        SuspendLayout();
        try{
            next.BringToFront();
            next.Visible=true;
            if(ActivePage!=null)ActivePage.Visible=false;
            ActivePage=next;
        }finally{ResumeLayout(true);}
    }
}

internal sealed class SettingsPage:FlowLayoutPanel {
    public Action? Build;
    public event Action? Sync;
    public SettingsPage(){
        DoubleBuffered=true;
        Visible=false;
        Dock=DockStyle.Fill;
        AutoScroll=true;
        WrapContents=false;
        FlowDirection=FlowDirection.TopDown;
    }
    public void Prepare(){
        if(Build==null)return;
        SuspendLayout();
        try{
            Build();
            Build=null;
        }finally{ResumeLayout(true);}
    }
    public void RefreshValues()=>Sync?.Invoke();

    // Hidden controls normally defer all native window creation until the first
    // click. Yield between handles so that the UI can service input and paint.
    public IEnumerable<Control> Warmup(){
        if(Visible)yield break;
        Prepare();
        foreach(var control in Descendants(this)){
            if(Visible)yield break;
            if(!control.IsHandleCreated)yield return control;
        }
        static IEnumerable<Control> Descendants(Control parent){
            yield return parent;
            foreach(Control child in parent.Controls)
                foreach(var control in Descendants(child))yield return control;
        }
    }
}
