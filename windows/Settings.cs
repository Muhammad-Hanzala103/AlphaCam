using Microsoft.Win32;

namespace AlphaCam;
sealed partial class Studio {
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    int limit=Preferences.Preview;
    bool reduce=Preferences.Flag(2),bridge=Preferences.Flag(4),mute=Preferences.Flag(1);
    readonly Button flashButton=ActionButton("Flash off"),orientationButton=ActionButton("Orientation"),focusButton=ActionButton("Refocus"),preferences=ActionButton("Settings");
    void SyncPreferences(){
        if(rx==null)return;
        bool hidden=!Visible || WindowState==FormWindowState.Minimized;
        rx.PreviewLimit=limit;
        rx.PreviewEnabled=limit!=0 && !hidden;
        rx.LowPower=!rx.Connected && studio.Status!=2;
        rx.Reduce=reduce;rx.Bridge=bridge;rx.Muted=mute;
        if(micMenuItem!=null)micMenuItem.Checked=mute;
    }
    async Task CameraCommand(int action){
        var source=rx;
        if(source?.Current is not Receiver.Quality q || !source.Extended)return;
        try{
            await source.SetQuality(q.Height,q.Mbps,q.Fps,action);
            if(source==rx && action==3)qualityNote.Text="Focus requested at the center.";
        }catch(Exception e) when(e is IOException or OperationCanceledException or ObjectDisposedException){
            qualityNote.Text="Camera command failed. Check the phone connection.";
        }
    }
    void Settings(){
        using var form=new Form{
            Text="AlphaCam settings",BackColor=Bg,ForeColor=Ink,Font=StudioTheme.Face(11),
            StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(750,584),
            MinimumSize=new Size(725,550),MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false,
            AutoScaleMode=AutoScaleMode.Dpi,AutoScaleDimensions=new SizeF(96,96),Padding=new Padding(18)
        };
        StudioTheme.Dark(form);
        var root=Stack(0,62);form.Controls.Add(root);
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,158));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));root.Controls.Add(layout);
        var nav=Stack(44,41,41,41,41,41,41,41,41,41,0);nav.Padding=new Padding(0,0,14,0);
        nav.Controls.Add(TextLine("Settings",18,Ink,true));
        var host=new SettingsPages{Dock=DockStyle.Fill,BackColor=Card,Margin=Padding.Empty};
        layout.Controls.Add(nav,0,0);layout.Controls.Add(host,1,0);
        var pages=new List<(Button Link,SettingsPage Page)>();
        int active=-1;
        void Highlight(Button button,bool selected){
            button.BackColor=selected?Teal:Bg;button.ForeColor=selected?Bg:Quiet;
            button.AccessibleDescription=selected?"Selected section":"Show section";
        }
        void SelectPage(int selected){
            if(selected==active)return;
            host.SelectPage(pages[selected].Page);
            if(active>=0)Highlight(pages[active].Link,false);
            Highlight(pages[selected].Link,true);
            active=selected;
        }
        SettingsPage Section(string title){
            var link=ActionButton(title);int index=pages.Count;
            Highlight(link,false);
            var page=new SettingsPage{BackColor=Card,Padding=new Padding(17,10,8,14),AccessibleName=title};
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
        void AddDials(SettingsPage page,int[] ids){
            foreach(int index in ids){
                var dial=Effects.Dials[index];
                if(dial.Options==null && dial.Max-dial.Min>1){
                    var slider=new SliderRow(index,studio.Value.Values[index],
                        n=>studio.Set(index,n),()=>StudioTheme.Show(form,Effects.Help[index],dial.Name));
                    void Fit(){
                        int room=page.ClientSize.Width-page.Padding.Horizontal-slider.Margin.Horizontal-3;
                        if(room>0)slider.Size=new Size(room,slider.LogicalToDeviceUnits(102));
                    }
                    slider.HandleCreated+=(_,_)=>Fit();
                    page.ClientSizeChanged+=(_,_)=>Fit();
                    page.Sync+=()=>slider.Sync(studio.Value.Values[index]);
                    page.Controls.Add(slider);
                    Fit();
                    continue;
                }
                var line=new TableLayoutPanel{Height=46,Width=445,ColumnCount=3,RowCount=1,Margin=new Padding(3,3,0,3)};
                line.RowStyles.Add(new RowStyle(SizeType.Percent,100));
                line.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,164));line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
                line.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,42));
                var details=ActionButton("?");
                details.AccessibleName="About "+dial.Name;details.AccessibleDescription=Effects.Help[index];
                details.Margin=new Padding(3,1,1,1);details.BackColor=Bg;details.ForeColor=Teal;
                details.Click+=(_,_)=>StudioTheme.Show(form,Effects.Help[index],dial.Name);
                line.Controls.Add(details,2,0);
                line.Controls.Add(TextLine(dial.Name,10,Ink),0,0);
                if(dial.Min==0 && dial.Max==1 && dial.Options==null){
                    var toggle=new CheckBox{AccessibleName=dial.Name,Checked=studio.Value.Values[index]!=0,Dock=DockStyle.Fill};
                    toggle.Click+=(_,_)=>studio.Set(index,toggle.Checked?1:0);
                    void Sync(){
                        toggle.Checked=studio.Value.Values[index]!=0;
                        toggle.Text=toggle.Checked?"On":"Off";
                    }
                    Sync();page.Sync+=Sync;
                    line.Controls.Add(toggle,1,0);
                }else if(dial.Options!=null){
                    var input=Selector();input.AccessibleName=dial.Name;input.BackColor=Bg;
                    input.Items.AddRange((dial.Options??"Off|On").Split('|'));
                    input.SelectedIndex=studio.Value.Values[index];
                    input.SelectionChangeCommitted+=(_,_)=>studio.Set(index,input.SelectedIndex);
                    page.Sync+=()=>{
                        int value=studio.Value.Values[index];
                        if(!input.DroppedDown && input.SelectedIndex!=value)input.SelectedIndex=value;
                    };
                    line.Controls.Add(input,1,0);
                }
                page.Controls.Add(line);
            }
        }
        var video=Section("Camera");
        Note(video,"Camera",true);
        Note(video,"Focus and light work without zoom. Changes apply immediately.");
        var resets=new FlowLayoutPanel{Width=445,Height=48,WrapContents=false};
        var clean=ActionButton("Original camera");var full=ActionButton("Full frame");
        foreach(var button in new[]{clean,full}){
            button.Dock=DockStyle.None;button.Size=new Size(210,40);button.BackColor=Bg;resets.Controls.Add(button);
        }
        clean.Click+=(_,_)=>studio.Set(-4,5);
        full.Click+=(_,_)=>studio.Set(-5,0);
        video.Controls.Add(resets);
        AddDials(video,[51,50,49,56,13]);
        Note(video,"Start video to change quality. Move bitrate fully left for Auto or choose 2 to 40 Mbps. Higher values use more data. Choose Apply.");
        Place(video,quality,65);Place(video,qualityNote,40);
        Place(video,orientationButton,40);Place(video,focusButton,40);Place(video,flashButton,40);
        Note(video,"Flash needs a supported lens. Click the live preview to focus. High speed capture may switch to 30 FPS.");
        var audio=Section("Microphone");
        Note(audio,"Phone microphone",true);
        Note(audio,"Video only sends no sound. To share sound, select a mic mode on the phone for this stream. PC mute silences the output. Stop on the phone to end capture.");
        var meter=Note(audio,"Waiting for phone audio");
        meter.ForeColor=Teal;
        var quiet=Toggle(audio,"Mute the phone microphone on Windows",mute);
        var suppress=Toggle(audio,"Reduce rumble and noise during pauses",reduce);
        var route=Toggle(audio,"Use CABLE Output for calling apps",bridge);
        var cableHelp=Note(audio,"");
        int cableRevision=0;
        async Task RefreshCable(){
            int revision=++cableRevision;
            if(route.Checked)cableHelp.Text="Checking call devices…";
            bool ready=route.Checked && await Task.Run(()=>PhoneAudio.Cable()>=0 && PhoneAudio.CallMicPresent());
            if(form.IsDisposed || revision!=cableRevision)return;
            cableHelp.Text=!route.Checked?"DirectShow only. Select AlphaCam Mic in a compatible app. No playback device is used.":ready?
                "Ready. Choose CABLE Output as the microphone. Keep headphones or speakers selected for playback.":
                "Enable the two installed VB Audio devices below. This keeps your normal speakers and microphone selected.";
        }
        audio.Build=()=>{_ = RefreshCable();};
        route.CheckedChanged+=async(_,_)=>await RefreshCable();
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
                await RefreshCable();
                if(!route.Checked)cableHelp.Text="Cable unavailable. In Windows Sound enable CABLE Input and CABLE Output, or install VB Audio Cable separately.";
                else cableHelp.Text="Both devices are enabled. Save settings, then select CABLE Output as the microphone in your call.";
            }catch(Exception){cableHelp.Text="Check your speakers and mic defaults, then enable both cable devices in Windows Sound.";}
            finally{check.Enabled=true;repairing=false;}
        };
        sound.Click+=(_,_)=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            Path.Combine(Environment.SystemDirectory,"control.exe"),"mmsys.cpl"){UseShellExecute=true});
        Note(audio,"CABLE Input is the virtual playback end used for calls. AlphaCam never plays your voice on your speakers.");
        using var refreshSound=new System.Windows.Forms.Timer{Interval=300};
        audio.Sync+=()=>{
            string message=rx?.Connected==true && rx.Media==0?"Video only   •   No microphone audio":
                rx?.Sound is PhoneAudio mic && Environment.TickCount64-Interlocked.Read(ref rx.LastSound)<750?
                (mute?"Muted on PC":$"{mic.Route}   •   {mic.LevelText}"):"Waiting for phone audio";
            if(meter.Text!=message)meter.Text=message;
        };
        refreshSound.Start();
        var studioPages=new[]{Section("Background"),Section("Video filters"),Section("Voice filters"),Section("Recording"),Section("Modes")};
        void BuildPanel(int tab){
            var page=studioPages[tab];
            Note(page,new[]{"Background studio","Video filters","Voice filters","Recording","Modes"}[tab],true);
            Note(page,new[]{
                "Changes are live. Phone AI needs an open preview. Choose files here before selecting them on the phone.",
                "Changes apply to preview, virtual camera and recording for this app session.",
                "Apply a preset or adjust each control. The lowest gate and expander values turn them off. Routing and mute are under Microphone.",
                "Saves to Videos / AlphaCam. Requires FFmpeg on PATH. Start the chosen inputs on the phone first. Format changes apply to the next take.",
                "Choose a mode or combine individual controls. Use the updated phone app and keep its preview open for face and hand effects. Auto bitrate is required for data saving."
            }[tab]);
            void Tool(string label,Action action){
                var b=ActionButton(label);b.BackColor=Bg;b.Dock=DockStyle.None;b.Width=420;b.Height=40;
                b.Click+=(_,_)=>action();page.Controls.Add(b);
            }
            if(tab==4){
                for(int i=0;i<Effects.Scenes.Length;i++){
                    int mode=i;
                    Tool(Effects.Scenes[i],()=>studio.Set(-4,mode));
                }
                Note(page,"Select ? for details about a control.");
            }
            if(tab==2){
                var presets=Selector();presets.Dock=DockStyle.None;presets.Width=420;presets.AccessibleName="Voice preset";
                presets.Items.AddRange(Effects.Voices);presets.Items.Add("Custom");
                presets.SelectionChangeCommitted+=(_,_)=>{if(presets.SelectedIndex is >=0 and <4)studio.Set(-1,presets.SelectedIndex);};
                page.Controls.Add(presets);
                Effects? changed=null;
                page.Sync+=()=>{
                    if(presets.DroppedDown || changed==studio.Value)return;
                    changed=studio.Value;
                    int n=Array.FindIndex(Effects.Presets,v=>changed.Values.AsSpan(20,15).SequenceEqual(v));
                    presets.SelectedIndex=n<0?4:n;
                };
            }
            if(tab==3){
                const string waiting="Start a stream to record or allow recording controls on your phone.";
                var status=Note(page,rx?.IsLive==true?"Ready":waiting);status.ForeColor=Teal;
                var allow=Toggle(page,"Allow phone recording controls until disconnect",studio.Remote);
                allow.Visible=rx?.IsLive==true;
                bool syncingAllow=false;
                allow.CheckedChanged+=(_,_)=>{if(!syncingAllow){studio.Remote=allow.Checked;studio.Notify();}};
                Tool("Start recording",()=>{if(rx!=null)studio.Record(true,rx);else studio.RecordNote="Start the receiver first.";});
                Tool("Stop recording",()=>studio.Stop());
                page.Sync+=()=>{
                    bool live=rx?.IsLive==true;
                    allow.Visible=live;
                    if(allow.Checked!=studio.Remote){syncingAllow=true;allow.Checked=studio.Remote;syncingAllow=false;}
                    status.Text=studio.RecordNote.Length==0?(live?"Ready":waiting):studio.RecordNote;
                };
            }
            int[] ids=tab switch{
                0=>[0,1,54,55,2,3,4,5,6,7,44,46,17],
                4=>[53,52,57,58,59,60,61],
                1=>[48,8,9,47,10,11,18,12,19,42,43,14,45,15,16],
                2=>Enumerable.Range(20,15).ToArray(),
                _=>Enumerable.Range(35,7).ToArray()
            };
            AddDials(page,ids);
            void Pick(string filter,int kind){
                using var dialog=new OpenFileDialog{Filter=filter,CheckFileExists=true};
                if(dialog.ShowDialog(form)!=DialogResult.OK)return;
                var path=dialog.FileName;
                studio.Files=kind switch{0=>studio.Files with{Photo=path},1=>studio.Files with{Clip=path},_=>studio.Files with{Curve=path}};
                studio.Set(kind==2?19:0,kind==2?4:kind==0?4:5);
            }
            if(tab==0){
                Tool("Choose photo",()=>Pick("Photos|*.jpg;*.jpeg;*.png;*.bmp",0));
                Tool("Choose looping video",()=>Pick("Local video|*.mp4;*.mov",1));
                Note(page,"Video needs FFmpeg. Remove to green gives keyable output for OBS. Files stay on this PC.");
            }
            if(tab==1)Tool("Load a 1D tone LUT",()=>Pick("Tone curve|*.cube",2));
            if(tab!=3)Tool("Reset this section",()=>{
                if(tab==2)studio.Set(-1,0);
                else foreach(int i in ids)studio.Set(i,Effects.Dials[i].Value);
            });
        }
        for(int i=0;i<studioPages.Length;i++){
            int tab=i;
            studioPages[i].Build=()=>BuildPanel(tab);
        }
        // Limit work per tick. No models or media are opened.
        using var prepare=new System.Windows.Forms.Timer{Interval=15};
        using var pending=studioPages.SelectMany(page=>page.Warmup()).GetEnumerator();
        prepare.Tick+=(_,_)=>{
            var budget=System.Diagnostics.Stopwatch.StartNew();
            do{
                if(!pending.MoveNext()){prepare.Stop();break;}
                _=pending.Current.Handle;
            }while(budget.ElapsedMilliseconds<6);
        };
        form.Shown+=(_,_)=>prepare.Start();
        refreshSound.Tick+=(_,_)=>host.ActivePage?.RefreshValues();
        var general=Section("General");
        Note(general,"Startup and preview",true);
        using var key=Registry.CurrentUser.OpenSubKey(RunKey);
        var startup=Toggle(general,"Open in the tray when I sign in",key?.GetValue("AlphaCam")!=null);
        var discover=Toggle(general,"Wait for the phone on WiFi when AlphaCam opens",Preferences.Flag(8));
        Note(general,"Waiting uses less power. Your phone starts the stream. The receiver returns to standby when you stop.");
        Note(general,"Windows preview frame rate");
        var frames=Selector();frames.Dock=DockStyle.None;frames.Width=Scale(360);frames.AccessibleName="Preview frame rate";
        frames.Items.AddRange(["Off   /   Camera output stays live","15 FPS   /   Low CPU","30 FPS   /   Balanced","60 FPS   /   Smooth"]);
        frames.SelectedIndex=Array.IndexOf(new[]{0,15,30,60},limit);general.Controls.Add(frames);
        Note(general,"This limit affects the local preview only. Minimize the receiver to skip preview conversion.");
        Place(general,output,80);
        SelectPage(1);
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(0,9,0,0)};
        var cancel=ActionButton("Close");var save=ActionButton("Save settings",true);
        foreach(var b in new[]{save,cancel}){b.Dock=DockStyle.None;b.Size=new Size(Scale(146),Scale(40));buttons.Controls.Add(b);}
        save.DialogResult=DialogResult.OK;cancel.DialogResult=DialogResult.Cancel;
        root.Controls.Add(buttons,0,1);form.CancelButton=cancel;form.AcceptButton=save;
        DialogResult result;
        inSettings=true;
        try{result=form.ShowDialog(this);}
        finally{inSettings=false;prepare.Stop();refreshSound.Stop();foreach(var c in shared)c.Parent?.Controls.Remove(c);}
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
