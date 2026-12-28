using Microsoft.Win32;

namespace AlphaCam;
sealed partial class Studio {
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    int limit=Preferences.Preview;
    bool reduce=Preferences.Flag(2),bridge=Preferences.Flag(4),mute=Preferences.Flag(1);
    readonly Button flashButton=ActionButton("Flash off"),orientationButton=ActionButton("Orientation"),focusButton=ActionButton("Refocus"),preferences=ActionButton("Settings");
    void SyncPreferences(){
        if(rx==null)return;
        rx.PreviewLimit=limit;
        rx.PreviewEnabled=limit!=0 && WindowState!=FormWindowState.Minimized;
        rx.Reduce=reduce;rx.Bridge=bridge;rx.Muted=mute;
    }
    async Task CameraCommand(int action){
        var source=rx;
        if(source?.Current is not Receiver.Quality q || !source.Extended)return;
        try{
            await source.SetQuality(q.Height,q.Mbps,q.Fps,action);
            if(source==rx && action==3)qualityNote.Text="Centre focus requested. Continuous focus resumes automatically.";
        }catch(Exception e) when(e is IOException or OperationCanceledException or ObjectDisposedException){
            qualityNote.Text="Camera command failed. Check the phone connection.";
        }
    }
    void Settings(){
        using var form=new Form{
            Text="AlphaCam settings",BackColor=Bg,ForeColor=Ink,Font=StudioTheme.Face(11),
            StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(750,584),
            MinimumSize=new Size(725,460),MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false,
            AutoScaleMode=AutoScaleMode.Dpi,AutoScaleDimensions=new SizeF(96,96),Padding=new Padding(18)
        };
        StudioTheme.Dark(form);
        var root=Stack(0,62);form.Controls.Add(root);
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,158));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));root.Controls.Add(layout);
        var nav=Stack(54,51,51,51,51,0);nav.Padding=new Padding(0,0,14,0);
        nav.Controls.Add(TextLine("Settings",18,Ink,true));
        var host=new Panel{Dock=DockStyle.Fill,BackColor=Card,Margin=Padding.Empty};
        layout.Controls.Add(nav,0,0);layout.Controls.Add(host,1,0);
        var pages=new List<(Button Link,FlowLayoutPanel Page)>();
        void SelectPage(int selected){
            for(int i=0;i<pages.Count;i++){
                var (button,page)=pages[i];page.Visible=i==selected;
                button.BackColor=i==selected?Teal:Bg;button.ForeColor=i==selected?Bg:Quiet;
                button.AccessibleDescription=i==selected?"Selected section":"Show section";
            }
        }
        FlowLayoutPanel Section(string title){
            var link=ActionButton(title);int index=pages.Count;
            var page=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoScroll=true,WrapContents=false,FlowDirection=FlowDirection.TopDown,
                BackColor=Card,Padding=new Padding(17,10,8,14),Visible=false,AccessibleName=title};
            link.Click+=(_,_)=>SelectPage(index);
            nav.Controls.Add(link,0,index+1);host.Controls.Add(page);pages.Add((link,page));return page;
        }
        int Scale(int value)=>value;
        int width=Scale(445);
        var shared=new List<Control>();
        void Place(FlowLayoutPanel panel,Control c,int height,int w=445){
            c.Dock=DockStyle.None;c.Size=new Size(Scale(w),Scale(height));c.Margin=new Padding(4,4,4,4);
            shared.Add(c);panel.Controls.Add(c);
        }
        Label Note(FlowLayoutPanel panel,string text,bool heading=false){
            var label=TextLine(text,heading?18:10,heading?Ink:Quiet,heading);
            label.Dock=DockStyle.None;label.AutoEllipsis=false;label.AutoSize=true;label.MaximumSize=new Size(width,0);
            label.Margin=new Padding(4,9,4,9);panel.Controls.Add(label);return label;
        }
        CheckBox Toggle(FlowLayoutPanel panel,string label,bool value){
            CheckBox c=new(){Text=label,AutoSize=true,Checked=value,ForeColor=Ink,Margin=new Padding(4,8,4,8),MaximumSize=new Size(width,0)};
            panel.Controls.Add(c);return c;
        }
        var conn=Section("Connection");
        Note(conn,"Connection",true);
        Note(conn,"Use the same network as your phone. For a USB cable, choose Change connection and select your phone.");
        Place(conn,routes,34);Place(conn,phoneAddress,34);Place(conn,refresh,40);
        Note(conn,"Changes to the connection apply immediately. Return to the preview to start the receiver.");
        Place(conn,help,100);Place(conn,pin,40);Place(conn,forget,40);
        var video=Section("Camera");
        Note(video,"Camera",true);
        Note(video,"Start video on your phone to control the stream. Apply sends the selected quality to the phone immediately.");
        Place(video,quality,65);Place(video,qualityNote,40);
        Place(video,orientationButton,40);Place(video,focusButton,40);Place(video,flashButton,40);
        Note(video,"Flash needs a supported lens. At 60 FPS, the phone manages focus. Stop video to turn the light off.");
        var audio=Section("Microphone");
        Note(audio,"Phone microphone",true);
        Note(audio,"Choose Microphone only or Video and microphone in phone Settings. Tap Start mic or Start with mic.");
        var meter=Note(audio,"Waiting for phone audio");
        meter.ForeColor=Teal;
        var quiet=Toggle(audio,"Mute the phone microphone on Windows",mute);
        var suppress=Toggle(audio,"Reduce rumble and noise during pauses",reduce);
        var route=Toggle(audio,"Use CABLE Output for calling apps",bridge);
        var cableHelp=Note(audio,"");
        void RefreshCable(){
            bool ready=PhoneAudio.Cable()>=0 && PhoneAudio.CallMicPresent();
            cableHelp.Text=!route.Checked?"DirectShow only. Select AlphaCam Mic in a compatible app. No playback device is used.":ready?
                "Ready. Choose CABLE Output as the microphone. Keep headphones or speakers selected for playback.":
                "Enable the two installed VB Audio devices below. This keeps your normal speakers and microphone selected.";
        }
        RefreshCable();route.CheckedChanged+=(_,_)=>RefreshCable();
        var check=ActionButton("Enable call devices");var sound=ActionButton("Windows Sound");
        var row=new FlowLayoutPanel{Width=width,Height=Scale(52),WrapContents=false};
        audio.Controls.Add(row);
        foreach(var b in new[]{check,sound}){b.Dock=DockStyle.None;b.Size=new Size(Scale(206),Scale(40));b.BackColor=Bg;row.Controls.Add(b);}
        bool repairing=false;
        form.FormClosing+=(_,e)=>{if(repairing && e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
        check.Click+=async(_,_)=>{
            repairing=true;check.Enabled=false;
            try{
                await CallDevices.Repair();
                route.Checked=PhoneAudio.Cable()>=0 && PhoneAudio.CallMicPresent();
                RefreshCable();
                if(!route.Checked)cableHelp.Text="Cable unavailable. In Windows Sound enable CABLE Input and CABLE Output, or install VB Audio Cable separately.";
                else cableHelp.Text="Both devices are enabled. Save settings, then select CABLE Output as the microphone in your call.";
            }catch(Exception){cableHelp.Text="Check your speakers and mic defaults, then enable both cable devices in Windows Sound.";}
            finally{check.Enabled=true;repairing=false;}
        };
        sound.Click+=(_,_)=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            Path.Combine(Environment.SystemDirectory,"control.exe"),"mmsys.cpl"){UseShellExecute=true});
        Note(audio,"CABLE Input is the virtual playback end used for calls. AlphaCam never plays your voice on your speakers.");
        using var refreshSound=new System.Windows.Forms.Timer{Interval=300};
        refreshSound.Tick+=(_,_)=>{
            if(!audio.Visible)return;
            string message=rx?.Sound is PhoneAudio mic && Environment.TickCount64-Interlocked.Read(ref rx.LastSound)<750?
                (mute?"Muted on PC":$"{mic.Route}   •   {mic.LevelText}"):"Waiting for phone audio";
            if(meter.Text!=message)meter.Text=message;
        };
        refreshSound.Start();
        var general=Section("General");
        Note(general,"Startup and preview",true);
        using var key=Registry.CurrentUser.OpenSubKey(RunKey);
        var startup=Toggle(general,"Open in the tray when I sign in",key?.GetValue("AlphaCam")!=null);
        var discover=Toggle(general,"Wait for the phone on WiFi when AlphaCam opens",Preferences.Flag(8));
        Note(general,"Only your phone can start the camera or microphone.");
        Note(general,"Windows preview frame rate");
        var frames=Selector();frames.Dock=DockStyle.None;frames.Width=Scale(360);frames.AccessibleName="Preview frame rate";
        frames.Items.AddRange(["Off   /   Camera output stays live","15 FPS   /   Low CPU","30 FPS   /   Balanced","60 FPS   /   Smooth"]);
        frames.SelectedIndex=Array.IndexOf(new[]{0,15,30,60},limit);general.Controls.Add(frames);
        Note(general,"This limit affects the local preview only. Minimize the receiver to skip preview conversion.");
        Place(general,output,80);
        SelectPage(0);
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(0,9,0,0)};
        var cancel=ActionButton("Close");var save=ActionButton("Save settings",true);
        foreach(var b in new[]{save,cancel}){b.Dock=DockStyle.None;b.Size=new Size(Scale(146),Scale(40));buttons.Controls.Add(b);}
        save.DialogResult=DialogResult.OK;cancel.DialogResult=DialogResult.Cancel;
        root.Controls.Add(buttons,0,1);form.CancelButton=cancel;form.AcceptButton=save;
        DialogResult result;
        try{result=form.ShowDialog(this);}
        finally{refreshSound.Stop();foreach(var c in shared)c.Parent?.Controls.Remove(c);}
        if(result!=DialogResult.OK)return;
        try{
            int fps=new[]{0,15,30,60}[frames.SelectedIndex];
            Preferences.Save(quiet.Checked,suppress.Checked,route.Checked,discover.Checked,fps);
            limit=fps;mute=quiet.Checked;reduce=suppress.Checked;bridge=route.Checked;
            SyncPreferences();
            autoArmed=discover.Checked;
            using var run=Registry.CurrentUser.CreateSubKey(RunKey);
            if(startup.Checked)run.SetValue("AlphaCam","\""+Application.ExecutablePath+"\" /tray");
            else if(key?.GetValue("AlphaCam")!=null)run.DeleteValue("AlphaCam",false);
        }catch(Exception e){StudioTheme.Show(this,e.Message,"Could not save settings");}
    }
}
