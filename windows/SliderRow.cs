namespace AlphaCam;

// Keep the text in its own bounds. TrackBar's preferred size must never
// determine the height of a row containing the name or current value.
internal sealed class SliderRow:Panel {
    readonly Label name=new(),value=new(),hint=new(),low=new(),high=new();
    readonly Button info=new();
    readonly TrackBar track=new();
    readonly SliderGuide guide;
    bool ready;
    public SliderRow(int index,int initial,Action<int> changed,Action explain){
        var dial=Effects.Dials[index];
        guide=SliderGuide.All[index];
        SuspendLayout();
        DoubleBuffered=true;
        Margin=new Padding(4,4,4,6);
        BackColor=Color.FromArgb(16,27,36);
        var muted=Color.FromArgb(183,204,215);
        var accent=Color.FromArgb(90,228,193);
        AccessibleName=dial.Name;
        void Line(Label label,string text,Color color,float size,bool strong=false){
            label.AutoSize=false;
            label.Text=text;label.ForeColor=color;label.Font=StudioTheme.Face(size,strong);
            label.TextAlign=ContentAlignment.MiddleLeft;label.UseMnemonic=false;
            Controls.Add(label);
        }
        Line(name,dial.Name,Color.FromArgb(240,248,250),11,true);
        Line(value,guide.Format(initial),accent,11,true);
        Line(hint,guide.Hint,muted,9.5f);
        Line(low,guide.Format(dial.Min),muted,9);
        Line(high,guide.Format(dial.Max),muted,9);
        high.TextAlign=value.TextAlign=ContentAlignment.MiddleRight;
        info.Text="?";info.ForeColor=accent;info.Font=StudioTheme.Face(10,true);
        info.FlatStyle=FlatStyle.Flat;info.FlatAppearance.BorderSize=0;
        info.BackColor=Color.FromArgb(30,49,60);info.Cursor=Cursors.Hand;
        info.AccessibleName="About "+dial.Name;info.AccessibleDescription=Effects.Help[index];
        info.Click+=(_,_)=>explain();
        track.SetRange(dial.Min,dial.Max);
        track.Value=initial;track.AutoSize=false;track.TickStyle=TickStyle.None;
        track.LargeChange=Math.Max(1,(dial.Max-dial.Min)/10);
        track.AccessibleName=dial.Name;track.AccessibleDescription=guide.Hint;
        track.BackColor=BackColor;
        track.ValueChanged+=(_,_)=>value.Text=guide.Format(track.Value);
        track.Scroll+=(_,_)=>changed(track.Value);
        Controls.Add(track);Controls.Add(info);
        ready=true;
        Size=new Size(445,102);
        ResumeLayout(true);
    }
    public void Sync(int n){
        if(!track.Capture && track.Value!=n)track.Value=n;
    }
    protected override void OnLayout(LayoutEventArgs e){
        base.OnLayout(e);
        if(!ready)return;
        int W=ClientSize.Width,H=ClientSize.Height;
        int Unit(int size)=>(int)Math.Round(size*H/102d);
        int side=Unit(14),end=Unit(68);
        name.SetBounds(side,Unit(5),W-Unit(178),Unit(30));
        value.SetBounds(W-Unit(160),Unit(5),Unit(100),Unit(30));
        info.SetBounds(W-Unit(44),Unit(6),Unit(30),Unit(28));
        hint.SetBounds(side,Unit(36),W-2*side,Unit(23));
        low.SetBounds(side,Unit(61),end,Unit(31));
        high.SetBounds(W-side-end,Unit(61),end,Unit(31));
        track.SetBounds(side+end,Unit(65),W-2*(side+end),Unit(32));
    }
}
