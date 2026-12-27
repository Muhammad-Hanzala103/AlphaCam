using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Win32;
using QRCoder;
using System.Diagnostics;

namespace AlphaCam;

internal static class Program {
    [STAThread]
    static void Main(string[] args){
        ApplicationConfiguration.Initialize();
        using Mutex mutex=new(true,@"Local\AlphaCam.Producer",out bool first);
        if(!first){MessageBox.Show("AlphaCam is already running. Check the system tray.","AlphaCam");return;}
        try{
            if(args.Contains("/unregister")){
                Registration.Apply(true);
                MessageBox.Show("AlphaCam devices removed. You can delete the extracted folder.","AlphaCam");
                return;
            }
            if(args.Contains("/register"))Registration.Apply(false);
            using var form=new Studio(args.Contains("/usb"),args.Contains("/lan"),args.Contains("/tray"));
            Application.Run(form);
        }catch(Exception e){MessageBox.Show(e.Message,"AlphaCam");}
    }
}

sealed partial class Studio:Form {
    static readonly Color Bg=Color.FromArgb(13,20,27), Card=Color.FromArgb(25,37,47), Ink=Color.FromArgb(234,244,247),
        Teal=Color.FromArgb(90,228,193), Quiet=Color.FromArgb(166,187,197);
    readonly Identity id=new();
    readonly FrameStore frames=new();
    readonly PictureBox view=new(){Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.FromArgb(6,12,16)};
    readonly Label state=TextLine("Ready to connect",11,Teal,true),status=TextLine("",10,Quiet),help=TextLine("",11,Ink),
        output=TextLine("",10,Quiet), stage=TextLine("Camera off",20,Quiet,true);
    readonly TextBox phoneAddress=new(){PlaceholderText="Phone WiFi IP    /    Auto detect",Dock=DockStyle.Fill,BackColor=Card,ForeColor=Ink,BorderStyle=BorderStyle.FixedSingle};
    readonly ComboBox routes=new(){Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=Card,ForeColor=Ink};
    readonly Button connect=ActionButton("Start receiver",true),forget=ActionButton("Forget phone"),refresh=ActionButton("Refresh");
    readonly NotifyIcon tray=new(){Text="AlphaCam   •   Idle",Icon=SystemIcons.Application};
    readonly System.Windows.Forms.Timer tick=new(){Interval=16};
    record Route(string Name,IPAddress Address,string? Serial=null, IPAddress? Mask=null){public override string ToString()=>Name;}
    readonly ComboBox resolution=Selector(),bitrate=Selector();
    readonly Button apply=ActionButton("Apply",true);
    readonly Label qualityNote=TextLine("Start video to adjust quality here",9,Quiet);
    Receiver.Quality? displayed;
    bool pending;
    long pendingAt;
    static ComboBox Selector()=>new(){Dock=DockStyle.Fill,FlatStyle=FlatStyle.Flat,
        DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Card,ForeColor=Ink,Margin=new Padding(0,6,6,0)};
    Bitmap? next;
    long lastImage;
    Receiver? rx;
    Usb? usb;
    int epoch;
    bool showingQR,opening,autoArmed,locked;
    long nextScan;
    string link="";
    static Label TextLine(string text,float size,Color color,bool bold=false)=>new(){
        Text=text,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),
        ForeColor=color,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,Margin=Padding.Empty};
    static Button ActionButton(string s,bool main=false){
        Button b=new(){Text=s,Cursor=Cursors.Hand,Dock=DockStyle.Fill,FlatStyle=FlatStyle.Flat,
            BackColor=main?Teal:Card,ForeColor=main?Bg:Ink,Font=new Font("Segoe UI",10,FontStyle.Bold),Margin=new Padding(0,4,0,4)};
        b.FlatAppearance.BorderSize=0;return b;
    }
    static TableLayoutPanel Stack(params int[] heights){
        TableLayoutPanel t=new(){Dock=DockStyle.Fill,Margin=Padding.Empty,RowCount=heights.Length,ColumnCount=1};
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach(int h in heights)t.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
        return t;
    }
    public Studio(bool autoUsb,bool autoLan,bool trayStart){
        Text="AlphaCam   |   Camera studio";Font=new Font("Segoe UI",11);
        BackColor=Bg; ForeColor=Ink; StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
        ClientSize=new Size(1070,650);MinimumSize=new Size(950,650);Padding=new Padding(28,16,28,18);
        var grid=Stack(68,0,42);Controls.Add(grid);
        var brand=TextLine("AlphaCam",23,Ink,true);
        var top=new Panel(){Dock=DockStyle.Fill,Margin=Padding.Empty};
        state.Dock=DockStyle.Right;state.Width=550;state.TextAlign=ContentAlignment.MiddleRight;
        top.Controls.Add(brand);top.Controls.Add(state);grid.Controls.Add(top,0,0);
        var cols=new TableLayoutPanel{ColumnCount=2,RowCount=1,Dock=DockStyle.Fill,Margin=Padding.Empty};
        cols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));cols.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,338));
        grid.Controls.Add(cols,0,1);
        var left=Stack(0,36,22,42,28);cols.Controls.Add(left,0,0);
        stage.TextAlign=ContentAlignment.MiddleCenter;stage.BackColor=view.BackColor;view.Controls.Add(stage);
        left.Controls.Add(view,0,0);left.Controls.Add(status,0,1);
        var quality=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=2,Margin=Padding.Empty};
        quality.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,46));
        quality.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,34));
        quality.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,20));
        quality.RowStyles.Add(new RowStyle(SizeType.Absolute,22));
        quality.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        quality.Controls.Add(TextLine("RESOLUTION",9,Teal,true),0,0);
        quality.Controls.Add(TextLine("BITRATE",9,Teal,true),1,0);
        resolution.Items.AddRange(["720p   /   30 FPS","1080p   /   30 FPS","720p   /   60 FPS","1080p   /   60 FPS"]);
        bitrate.Items.Add("Auto");
        for(int m=2;m<=40;m++)bitrate.Items.Add($"{m} Mbps");
        quality.Controls.Add(resolution,0,1);quality.Controls.Add(bitrate,1,1);quality.Controls.Add(apply,2,1);
        left.Controls.Add(quality,0,2);left.SetRowSpan(quality,2);left.Controls.Add(qualityNote,0,4);
        resolution.SelectedIndex=bitrate.SelectedIndex=0;
        QualityIdle();
        apply.Click+=async(_,_)=>{
            var source=rx;
            if(source?.Current==null)return;
            pending=true;pendingAt=Environment.TickCount64;apply.Enabled=false;
            qualityNote.Text="Waiting for phone confirmation";
            try{await source.SetQuality(resolution.SelectedIndex%2==0?720:1080,bitrate.SelectedIndex==0?0:bitrate.SelectedIndex+1,resolution.SelectedIndex>=2?60:30);}
            catch(Exception e) when(e is IOException or OperationCanceledException or ObjectDisposedException){
                if(source==rx){pending=false;apply.Enabled=true;qualityNote.Text="Could not apply. Check the connection.";}
            }
        };
        var controls=Stack(30,36,36,48,44,44,44,0,40,40);controls.Padding=new Padding(25,2,0,0);cols.Controls.Add(controls,1,0);
        controls.Controls.Add(TextLine("CONNECTION",9,Teal,true),0,0);controls.Controls.Add(routes,0,1);
        controls.Controls.Add(phoneAddress,0,2);
        routes.SelectedIndexChanged+=(_,_)=>phoneAddress.Visible=routes.SelectedItem is Route {Serial:null};
        controls.Controls.Add(connect,0,3);controls.Controls.Add(refresh,0,4);
        routes.AccessibleName="Connection";phoneAddress.AccessibleName="Phone WiFi address";
        resolution.AccessibleName="Resolution and stream frame rate";bitrate.AccessibleName="Video bitrate";
        view.AccessibleName="Live phone preview";state.AccessibleName="Stream status";
        var tools=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
        tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,53));tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,47));
        tools.Controls.Add(orientationButton);tools.Controls.Add(focusButton);
        orientationButton.Enabled=focusButton.Enabled=false;
        orientationButton.Click+=async(_,_)=>await CameraCommand((rx!.Flags&1)==0?2:1);
        focusButton.Click+=async(_,_)=>await CameraCommand(3);
        preferences.Click+=(_,_)=>Settings();
        var options=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
        options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,53));options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,47));
        flashButton.Enabled=false;
        flashButton.Click+=async(_,_)=>await CameraCommand((rx!.Flags&16)==0?4:5);
        options.Controls.Add(preferences);options.Controls.Add(flashButton);
        controls.Controls.Add(tools,0,5);controls.Controls.Add(options,0,6);
        controls.Controls.Add(help,0,7);
        var pin=ActionButton("Manual pairing");controls.Controls.Add(pin,0,8);controls.Controls.Add(forget,0,9);
        grid.Controls.Add(output,0,2);
        pin.Click+=(_,_)=>MessageBox.Show(this,"On the phone, choose Manual pairing and enter this fingerprint.\n\n"+
            string.Join("  ",id.Pin[..32].Chunk(4).Select(c=>new string(c)))+
            "\n\nPress Start on the phone. Check that the confirmation on both screens matches before accepting.","Verify your PC");
        connect.Click+=async(_,_)=>{autoArmed=false;if(rx==null)await Open();else Stop();};
        refresh.Click+=async(_,_)=>{autoArmed=false;if(rx!=null)Stop();await Discover(false);};
        forget.Click+=(_,_)=>{
            if(MessageBox.Show(this,"Remove the trusted phone and stop video?","Forget phone",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            Stop();id.Forget();Idle();
        };
        var menu=new ContextMenuStrip();
        menu.Items.Add("Show AlphaCam",null,(_,_)=>Restore());menu.Items.Add("Stop camera",null,(_,_)=>Stop());
        menu.Items.Add("Exit",null,(_,_)=>Close());
        tray.ContextMenuStrip=menu;tray.DoubleClick+=(_,_)=>Restore();tray.Visible=true;
        SystemEvents.SessionSwitch+=OnLock;
        FormClosing+=(_,_)=>{SystemEvents.SessionSwitch-=OnLock;tick.Stop();Stop();tray.Visible=false;tray.Dispose();};
        FormClosed+=(_,_)=>{id.Dispose();frames.Dispose();};
        Shown+=async(_,_)=>{
            if(trayStart && id.Peer!=null)WindowState=FormWindowState.Minimized;
            bool discover=!autoUsb && (autoLan || (id.Peer!=null && ReadOption("Discovery",true)));
            autoArmed=discover;Idle();
            if(discover)await AutoOpen();
            else await Discover(autoUsb);
        };
        tick.Tick+=async(_,_)=>{
            if(rx==null && autoArmed && !locked && !opening && Environment.TickCount64>=nextScan)await AutoOpen();
            UpdateImage();
        };tick.Start();
        Resize+=(_,_)=>SyncPreferences();
    }
    void Restore(){Show();WindowState=FormWindowState.Normal;Activate();}
    async Task AutoOpen(){
        nextScan=Environment.TickCount64+5000;
        await Discover(false,true);
        if(!autoArmed || locked || IsDisposed || rx!=null)return;
        var nic=routes.Items.Cast<Route>().FirstOrDefault(r=>r.Serial==null);
        if(nic!=null){routes.SelectedItem=nic;await Open();}
        else state.Text="Waiting for a local network";
    }
    void OnLock(object sender,SessionSwitchEventArgs e){
        if(!IsHandleCreated||IsDisposed)return;
        if(e.Reason==SessionSwitchReason.SessionLock)BeginInvoke(()=>{
            locked=true;bool resume=autoArmed;Stop();autoArmed=resume;
        });
        if(e.Reason==SessionSwitchReason.SessionUnlock)BeginInvoke(()=>{locked=false;nextScan=0;});
    }
    void QualityIdle(){
        displayed=null;pending=false;
        apply.Enabled=resolution.Enabled=bitrate.Enabled=false;
        qualityNote.Text="Start video to adjust quality here";
    }
    void UpdateQuality(){
        var q=rx?.Current;
        if(q==null){if(displayed!=null)QualityIdle();return;}
        bool match=(resolution.SelectedIndex%2==0?720:1080)==q.Height && (resolution.SelectedIndex>=2?60:30)==q.Fps &&
            (bitrate.SelectedIndex==0?0:bitrate.SelectedIndex+1)==q.Mbps;
        if(pending && !match){
            if(Environment.TickCount64-pendingAt<6000)return;
            pending=false;apply.Enabled=true;displayed=null;
            qualityNote.Text="Phone kept its previous settings";return;
        }
        if(!pending && q==displayed)return;
        if(pending || displayed==null || displayed.Height!=q.Height || displayed.Fps!=q.Fps || displayed.Mbps!=q.Mbps){
            resolution.SelectedIndex=(q.Height==720?0:1)+(q.Fps==60?2:0);
            bitrate.SelectedIndex=q.Mbps==0?0:q.Mbps-1;
        }
        displayed=q;pending=false;apply.Enabled=resolution.Enabled=bitrate.Enabled=true;
        qualityNote.Text=$"Phone   /   {q.Height}p {q.Fps} FPS     •     Target   {q.Target/1e6:F1} Mbps"+
            (q.Mbps==0?"    •    Auto":q.Target!=q.Mbps*1000000?"    •    Limited by phone":"    •    Manual");
    }
    void Idle(){
        QualityIdle();
        stage.Text="Camera off";stage.Visible=true;
        state.Text="Ready to connect";
        status.Text="H.264 video    /    Optional Opus microphone";
        help.Text=id.Peer!=null?"Choose Ethernet for WiFi or USB for a cable. Start the receiver, then tap Start on your phone.":"Choose a connection and start the receiver. Scan the QR on your phone, then tap Start.";
        forget.Enabled=id.Peer!=null;
        using var key=Registry.CurrentUser.OpenSubKey(@"Software\Classes\CLSID\{746FE98D-B912-4F26-B29E-03F6B0EBA247}\InprocServer32");
        output.Text=File.Exists(key?.GetValue(null) as string)?"Output    /    AlphaCam      •      VCam input    /    AlphaCam      •      Closing this window stops video":"Camera is not registered. Run Register camera from the Windows folder.";
    }
    async Task Discover(bool auto,bool lanOnly=false){
        connect.Enabled=refresh.Enabled=false;
        routes.Items.Clear();
        List<(string id,string state)> devices=[];
        try{if(!lanOnly)devices=await Task.Run(Usb.Devices);}
        catch{status.Text="USB needs Android Platform Tools. WiFi is available without ADB.";}
        if(IsDisposed)return;
        foreach(var d in devices.Where(d=>d.state=="device"))
            routes.Items.Add(new Route(devices.Count==1?"USB   /   Android phone":"USB   /   "+d.id,IPAddress.Loopback,d.id));
        if(devices.Any(d=>d.state!="device"))status.Text="Unlock the phone, allow USB debugging, then refresh.";
        if(devices.Count==0&&!lanOnly)status.Text="No USB phone found. Check the cable or select a WiFi address.";
        phoneAddress.Text="";
        if(IsDisposed)return;
        foreach(var nic in NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211).OrderByDescending(n=>n.GetIPProperties().GatewayAddresses.Any(g=>g.Address.AddressFamily==AddressFamily.InterNetwork)).ThenByDescending(n=>n.NetworkInterfaceType==NetworkInterfaceType.Ethernet)){
            foreach(var entry in nic.GetIPProperties().UnicastAddresses.Where(a=>a.Address.AddressFamily==AddressFamily.InterNetwork)){
                byte[] a=entry.Address.GetAddressBytes();
                if(a[0]==10 || a[0]==192 && a[1]==168 || a[0]==172 && a[1]>=16 && a[1]<=31)
                    routes.Items.Add(new Route((nic.NetworkInterfaceType==NetworkInterfaceType.Ethernet?"Ethernet":"WiFi")+"   /   "+entry.Address,entry.Address,null,entry.IPv4Mask));
            }
        }
        if(routes.Items.Count>0 && devices.Count<2)routes.SelectedIndex=0;
        refresh.Enabled=true;connect.Enabled=routes.Items.Count>0;
        if(auto && devices.Count==1 && routes.SelectedItem is Route {Serial:not null})await Open();
    }
    async Task Open(){
        if(opening || routes.SelectedItem is not Route r){state.Text="Select a connection first";return;}
        opening=true;connect.Enabled=refresh.Enabled=routes.Enabled=forget.Enabled=false;
        int run=++epoch;
        try{
            IPAddress? target=null;
            if(r.Serial==null && phoneAddress.Text.Trim()!="" &&
                (!IPAddress.TryParse(phoneAddress.Text.Trim(),out target)||r.Mask==null||!Receiver.Within(target,r.Address,r.Mask)))
                throw new IOException("Enter the phone WiFi IP on this network.");
            phoneAddress.Enabled=false;
            if(r.Serial!=null){
                var bridge=await Task.Run(()=>new Usb(r.Serial));
                if(epoch!=run||IsDisposed){bridge.Dispose();return;}usb=bridge;
            }
            link=r.Serial!=null?"USB":r.Name.Split(' ')[0];
            rx=new Receiver(r.Address,id,frames,msg=>{
                if(!IsDisposed && IsHandleCreated)BeginInvoke(()=>{if(run==epoch)state.Text=msg;});
            },code=> !IsDisposed && (bool)Invoke(()=>run==epoch && MessageBox.Show(this,
                "Does your phone show  "+code+"  ?\nOnly approve a match.","Pair AlphaCam",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes),
                img=>{if(run!=epoch){img?.Dispose();return;}Interlocked.Exchange(ref next,img)?.Dispose();Interlocked.Exchange(ref lastImage,img==null?0:Environment.TickCount64);},target,r.Mask,reduce,bridge,mute,limit);
            SyncPreferences();state.Text="Waiting for phone";
            help.Text=link+"    /    "+r.Address+"\n\n"+(id.Peer==null?"Scan the QR with AlphaCam on the phone, then tap Start.":(r.Serial!=null?"Tap USB, then Start on the phone.":"Tap WiFi and Start on your phone."))+
                "\nChoose AlphaCam in VCam or OBS.";
            connect.Text="Stop receiver";connect.BackColor=Color.LightSalmon;refresh.Text="Change connection";
            forget.Enabled=id.Peer!=null;
            tray.Text="AlphaCam   •   "+link+" receiver active";
            if(id.Peer==null){
                using var data=QRCodeGenerator.GenerateQrCode(rx.Payload,QRCodeGenerator.ECCLevel.M);
                using var qr=new PngByteQRCode(data);
                using MemoryStream bytes=new(qr.GetGraphic(8));
                using var image=new Bitmap(bytes);
                SetImage(new Bitmap(image));showingQR=true;
            }else stage.Text="Waiting for phone";
        }catch(Exception e){Stop();state.Text=e.Message;}
        finally{opening=false;refresh.Enabled=connect.Enabled=true;if(rx==null)routes.Enabled=true;}
    }
    void SetImage(Bitmap? b){
        var old=view.Image;view.Image=b;
        if(b!=null && !showingQR && rx!=null && old is Bitmap bitmap)rx.Recycle(bitmap);
        else old?.Dispose();
        stage.Visible=b==null;
    }
    void UpdateImage(){
        tick.Interval=rx?.Media==2?200:rx?.IsLive==true && WindowState!=FormWindowState.Minimized && limit!=0 ? (limit>=60?15:30):220;
        if(rx==null)return;
        UpdateQuality();
        bool live=rx.IsLive;
        orientationButton.Enabled=live && rx.Extended && rx.Current!=null;
        bool videoFresh=rx.Connected && Environment.TickCount64-Interlocked.Read(ref rx.LastFrame)<750 && rx.Media!=2;
        flashButton.Enabled=videoFresh && orientationButton.Enabled && rx.TorchControl && (rx.Flags&8)!=0;
        string light=!videoFresh?"Flash":(rx.Flags&16)!=0?"Flash on":(rx.TorchControl && (rx.Flags&8)==0?"No flash":"Flash off");
        if(flashButton.Text!=light){
            flashButton.Text=light;flashButton.BackColor=light=="Flash on"?Teal:Card;
            flashButton.ForeColor=light=="Flash on"?Bg:Ink;
        }
        focusButton.Enabled=orientationButton.Enabled && (rx.Flags&4)!=0 && (rx.Flags&2)==0;
        string turn=orientationButton.Enabled?((rx.Flags&1)==0?"To portrait":"To landscape"):"Orientation";
        if(orientationButton.Text!=turn)orientationButton.Text=turn;
        string focus=live && (rx.Flags&2)!=0?"Auto focus":"Refocus";
        if(focusButton.Text!=focus)focusButton.Text=focus;
        if(id.Peer==null){
            status.Text=$"{link}    /    Private invitation expires in {rx.Remaining} seconds";
            if(rx.Remaining<=0){Stop();state.Text="QR expired. Start the receiver again.";}
            return;
        }
        if(showingQR){SetImage(null);showingQR=false;forget.Enabled=true;help.Text="Paired. Use the same link on both devices.\n\nSelect AlphaCam in VCam. For effects, select VCam Camera in OBS.";}
        var caption=link+(rx.Media==2?"    /    Mic only":"    /    H.264")+(rx.Media!=0?"    /    Opus 48 kHz mono    /    "+(mute?"Muted on PC":rx.Sound?.Route):"    /    Video only");
        if(status.Text!=caption)status.Text=caption;
        var trayMessage=live?"AlphaCam   •   Live on "+link:"AlphaCam   •   Waiting for phone";
        if(tray.Text!=trayMessage)tray.Text=trayMessage;
        var b=Interlocked.Exchange(ref next,null);
        if(Environment.TickCount64-Interlocked.Read(ref lastImage)>400){
            b?.Dispose();if(view.Image!=null)SetImage(null);stage.Text=!live?"Waiting for phone":rx.Media!=2?"Preview off":mute?"Microphone muted":
                $"Phone microphone   •   {rx.Sound?.LevelText}\n{(rx.Sound?.Route=="AlphaCam Mic and CABLE Output"?"Select CABLE Output in your call":rx.Sound?.Route)}";
        }else if(b!=null)SetImage(b);
    }
    void Stop(){
        autoArmed=false;
        flashButton.Enabled=false;flashButton.Text="Flash off";flashButton.BackColor=Card;flashButton.ForeColor=Ink;
        orientationButton.Enabled=focusButton.Enabled=false;
        epoch++;rx?.Dispose();rx=null;usb?.Dispose();usb=null;
        Interlocked.Exchange(ref next,null)?.Dispose();SetImage(null);showingQR=false;
        connect.Text="Start receiver";connect.BackColor=Teal;phoneAddress.Enabled=true;routes.Enabled=true;refresh.Text="Refresh";
        tray.Text="AlphaCam   •   Idle";Idle();
    }
}
