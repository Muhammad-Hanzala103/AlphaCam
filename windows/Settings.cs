using Microsoft.Win32;

namespace AlphaCam;
sealed partial class Studio {
    const string PrefKey=@"Software\AlphaCam\Studio";
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static bool ReadOption(string name,bool defaultValue=false){
        using var key=Registry.CurrentUser.OpenSubKey(PrefKey);
        return key?.GetValue(name) is int value?value!=0:defaultValue;
    }
    static int ReadLimit(){
        using var key=Registry.CurrentUser.OpenSubKey(PrefKey);
        return key?.GetValue("Preview") is int n && n is 0 or 15 or 30 or 60?n:30;
    }
    int limit=ReadLimit();
    bool reduce=ReadOption("Reduce"),bridge=ReadOption("Cable"),mute=ReadOption("Mute");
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
            Text="AlphaCam settings",BackColor=Bg,ForeColor=Ink,Font=new Font("Segoe UI",11),
            StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(570,500),
            MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog,
            AutoScaleMode=AutoScaleMode.Dpi,AutoScaleDimensions=new SizeF(96,96),Padding=new Padding(18)
        };
        var layout=Stack(0,52);form.Controls.Add(layout);
        var tabs=new TabControl{Dock=DockStyle.Fill,AccessibleName="Settings categories"};
        layout.Controls.Add(tabs,0,0);
        FlowLayoutPanel Section(string title){
            var tab=new TabPage(title){BackColor=Card,ForeColor=Ink,Padding=new Padding(15)};
            var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoScroll=true,WrapContents=false,FlowDirection=FlowDirection.TopDown};
            tab.Controls.Add(panel);tabs.TabPages.Add(tab);return panel;
        }
        Label Note(FlowLayoutPanel panel,string text,bool heading=false){
            var label=TextLine(text,heading?13:10,heading?Teal:Ink,heading);
            label.Dock=DockStyle.None;label.AutoEllipsis=false;label.AutoSize=true;label.MaximumSize=new Size(454,0);
            label.Margin=new Padding(4,9,4,9);
            panel.Controls.Add(label);return label;
        }
        CheckBox Toggle(FlowLayoutPanel panel,string label,bool value){
            CheckBox c=new(){Text=label,AutoSize=true,Checked=value,ForeColor=Ink,Margin=new Padding(4,8,4,8)};
            panel.Controls.Add(c);return c;
        }
        var connection=Section("Connection");
        Note(connection,"Start from your phone",true);
        using var key=Registry.CurrentUser.OpenSubKey(RunKey);
        var startup=Toggle(connection,"Open in the tray when I sign in",key?.GetValue("AlphaCam")!=null);
        var discover=Toggle(connection,"Wait for the phone on WiFi when AlphaCam opens",ReadOption("Discovery",true));
        Note(connection,"Open AlphaCam on your phone and tap Start. Your PC can use Ethernet on the same router. If discovery fails, enter the phone IP in the main window.");
        Note(connection,"The receiver must be running. Starting Windows never turns on the phone camera or mic. Closing the window stops the receiver.");
        var video=Section("Video");
        Note(video,"Windows preview",true);
        var frames=Selector();frames.Dock=DockStyle.None;frames.Width=350;frames.AccessibleName="Preview frame rate";
        frames.Items.AddRange(["Off   /   Camera output stays live","15 FPS   /   Low CPU","30 FPS   /   Balanced","60 FPS   /   Smooth"]);
        frames.SelectedIndex=Array.IndexOf(new[]{0,15,30,60},limit);video.Controls.Add(frames);
        Note(video,"This limit only affects the preview. Minimizing skips preview conversion. Set the actual stream size, FPS and bitrate under the main preview.");
        Note(video,"Focus and orientation",true);
        Note(video,"Use Refocus to focus at the centre, or tap the phone preview at 30 FPS. High speed capture uses camera managed focus. The orientation button changes both screens.");
        var audio=Section("Microphone");
        Note(audio,"Phone audio",true);
        Note(audio,"On the phone, select Settings and choose video with microphone or microphone only. Choose AlphaCam Mic in a DirectShow client.");
        var quiet=Toggle(audio,"Mute microphone output on this PC",mute);
        var suppress=Toggle(audio,"Reduce rumble and noise during pauses",reduce);
        var route=Toggle(audio,"Send to VB Audio virtual cable for calls",bridge);
        var cableHelp=Note(audio,"");
        void RefreshCable(){
            cableHelp.Text=PhoneAudio.Cable()>=0 && PhoneAudio.CallMicPresent()
                ?"Cable ready. Select CABLE Output as the microphone in your call. Keep your usual speakers."
                :"Check Windows Sound. Under Playback enable CABLE Input. Under Recording enable CABLE Output. Right click the list to show disabled devices. If both are missing, install VB Audio Cable.";
        }
        RefreshCable();
        var checkCable=ActionButton("Check cable again");
        checkCable.Dock=DockStyle.None;checkCable.Size=new Size(225,38);
        checkCable.Click+=(_,_)=>RefreshCable();audio.Controls.Add(checkCable);
        var meter=Note(audio,"No audio received");
        using var refreshSound=new System.Windows.Forms.Timer{Interval=250};
        refreshSound.Tick+=(_,_)=>meter.Text=rx?.Sound is PhoneAudio mic ? $"{mic.Route}   •   {mic.LevelText}":"No audio received";
        refreshSound.Start();
        var buttons=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1};
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        var cancel=ActionButton("Cancel");var save=ActionButton("Save settings",true);
        save.DialogResult=DialogResult.OK;cancel.DialogResult=DialogResult.Cancel;
        buttons.Controls.Add(cancel);buttons.Controls.Add(save);layout.Controls.Add(buttons,0,1);
        form.CancelButton=cancel;form.AcceptButton=save;
        if(form.ShowDialog(this)!=DialogResult.OK)return;
        try{
            using var prefs=Registry.CurrentUser.CreateSubKey(PrefKey);
            limit=new[]{0,15,30,60}[frames.SelectedIndex];mute=quiet.Checked;reduce=suppress.Checked;bridge=route.Checked;
            prefs.SetValue("Mute",mute?1:0);prefs.SetValue("Preview",limit);prefs.SetValue("Discovery",discover.Checked?1:0);
            prefs.SetValue("Reduce",reduce?1:0);prefs.SetValue("Cable",bridge?1:0);
            SyncPreferences();
            if(!discover.Checked)autoArmed=false;
            using var run=Registry.CurrentUser.CreateSubKey(RunKey);
            if(startup.Checked)run.SetValue("AlphaCam","\""+Application.ExecutablePath+"\" /tray");
            else if(key?.GetValue("AlphaCam")!=null)run.DeleteValue("AlphaCam",false);
        }catch(Exception e){MessageBox.Show(this,e.Message,"Could not save settings");}
    }
}
