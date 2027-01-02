using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Win32;
using QRCoder;
using System.Diagnostics;

namespace AlphaCam;

internal static class Program {
    internal const string ShowEventName=@"Local\AlphaCam.ShowWindow";
    [STAThread]
    static void Main(string[] args){
        ApplicationConfiguration.Initialize();
#pragma warning disable WFO5001
        if(!SystemInformation.HighContrast)Application.SetColorMode(SystemColorMode.Dark);
#pragma warning restore WFO5001
        using Mutex mutex=new(true,@"Local\AlphaCam.Producer",out bool first);
        if(!first){
            try{
                using var show=EventWaitHandle.OpenExisting(ShowEventName);
                show.Set();
            }catch(WaitHandleCannotBeOpenedException){
                StudioTheme.Show("AlphaCam is already running. Check the system tray.","AlphaCam");
            }
            return;
        }
        try{
            if(args.Contains("/unregister")){
                Registration.Apply(true);
                StudioTheme.Show("AlphaCam devices removed. You can delete the extracted folder.","AlphaCam");
                return;
            }
            if(args.Contains("/register"))Registration.Apply(false);
            using var form=new Studio(args.Contains("/usb"),args.Contains("/lan"),args.Contains("/tray"));
            Application.Run(form);
        }catch(Exception e){StudioTheme.Show(e.Message,"AlphaCam");}
    }
}

sealed partial class Studio:Form {
    static readonly Color Bg=Color.FromArgb(13,20,27), Card=Color.FromArgb(25,37,47), Ink=Color.FromArgb(234,244,247),
        Teal=Color.FromArgb(90,228,193), Quiet=Color.FromArgb(166,187,197);
    readonly StudioBus studio=new();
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
    readonly ComboBox resolution=Selector();
    readonly TrackBar bitrate=new(){Minimum=1,Maximum=40,Value=1,TickStyle=TickStyle.None,AutoSize=false,Dock=DockStyle.Fill};
    int SelectedRate=>bitrate.Value==1?0:bitrate.Value;
    readonly Button pin=ActionButton("Manual pairing");
    readonly TableLayoutPanel quality=new(){Dock=DockStyle.Fill,ColumnCount=3,RowCount=2,Margin=Padding.Empty};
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
    bool showingQR,opening,autoArmed,locked,inSettings,exiting,startHidden;
    readonly EventWaitHandle showSignal=new(false,EventResetMode.AutoReset,Program.ShowEventName);
    RegisteredWaitHandle? showWait;
    long changedNetwork;
    void OnNetworkChanged(object? sender,EventArgs args)=>
        Interlocked.Exchange(ref changedNetwork,Environment.TickCount64+1500);
    ToolStripMenuItem? micMenuItem;
    ToolStripMenuItem? powerMenuItem;
    long nextScan;
    string link="";
    static Label TextLine(string text,float size,Color color,bool bold=false)=>new(){
        Text=text,Font=StudioTheme.Face(size,bold),UseCompatibleTextRendering=size>=17,
        ForeColor=color,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,Margin=Padding.Empty};
    static Button ActionButton(string s,bool main=false){
        Button b=new StudioButton(){Text=s,Cursor=Cursors.Hand,Dock=DockStyle.Fill,FlatStyle=FlatStyle.Flat,
            BackColor=main?Teal:Card,ForeColor=main?Bg:Ink,Font=StudioTheme.Face(10,true),Margin=new Padding(0,4,0,4)};
        b.FlatAppearance.BorderSize=0;return b;
    }
    sealed class StudioButton:Button {
        protected override void OnPaint(PaintEventArgs e){
            if(Enabled || SystemInformation.HighContrast){base.OnPaint(e);return;}
            e.Graphics.Clear(Color.FromArgb(31,46,57));
            TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Quiet,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        }
    }
    static TableLayoutPanel Stack(params int[] heights){
        TableLayoutPanel t=new(){Dock=DockStyle.Fill,Margin=Padding.Empty,RowCount=heights.Length,ColumnCount=1};
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach(int h in heights)t.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
        return t;
    }
    public Studio(bool autoUsb,bool autoLan,bool trayStart){
        startHidden=trayStart;
        Text="AlphaCam   |   Camera studio";Font=StudioTheme.Face(11);StudioTheme.Dark(this);
        var appIcon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        if(appIcon!=null){Icon=appIcon;tray.Icon=appIcon;}
        BackColor=Bg; ForeColor=Ink; StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
        ClientSize=new Size(930,606);MinimumSize=new Size(650,460);Padding=new Padding(24,0,24,14);
        var grid=Stack(74,0,70);Controls.Add(grid);
        var top=new TableLayoutPanel{ColumnCount=3,RowCount=1,Dock=DockStyle.Fill,Margin=Padding.Empty};
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,180));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,126));
        top.Controls.Add(TextLine("AlphaCam",21,Ink,true),0,0);
        state.TextAlign=ContentAlignment.MiddleCenter;top.Controls.Add(state,1,0);
        preferences.Margin=new Padding(8,16,0,16);top.Controls.Add(preferences,2,0);
        grid.Controls.Add(top,0,0);
        stage.Paint+=(_,e)=>{
            if(stage.Height<224 || stage.Width<300 || stage.Text!="Tap Start on your phone")return;
            e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int cx=stage.Width/2,cy=stage.Height/2-63;
            using var line=new Pen(Teal,2.5f);
            using var edge=new Pen(Color.FromArgb(40,79,77),1.6f);
            e.Graphics.DrawEllipse(edge,cx-28,cy-28,56,56);
            e.Graphics.DrawEllipse(line,cx-20,cy-20,40,40);
            for(int n=0;n<6;n++){
                double a=n*Math.PI/3;
                e.Graphics.DrawLine(line,cx+19*(float)Math.Cos(a),cy+19*(float)Math.Sin(a),
                    cx+9*(float)Math.Cos(a+1.1),cy+9*(float)Math.Sin(a+1.1));
            }
        };
        stage.SizeChanged+=(_,_)=>stage.Invalidate();
        stage.TextAlign=ContentAlignment.MiddleCenter;stage.BackColor=view.BackColor;view.Controls.Add(stage);
        view.SizeMode=PictureBoxSizeMode.Zoom;grid.Controls.Add(view,0,1);
        var foot=new TableLayoutPanel{ColumnCount=2,RowCount=1,Dock=DockStyle.Fill,Margin=Padding.Empty};
        foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foot.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,174));
        connect.Margin=new Padding(4,13,0,9);foot.Controls.Add(status,0,0);foot.Controls.Add(connect,1,0);grid.Controls.Add(foot,0,2);
        quality.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,42));
        quality.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,38));
        quality.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,20));
        quality.RowStyles.Add(new RowStyle(SizeType.Absolute,22));
        quality.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        quality.Controls.Add(TextLine("Resolution",10,Ink,true),0,0);
        var rateText=TextLine("Live bitrate   Auto",10,Teal,true);
        quality.Controls.Add(rateText,1,0);
        bitrate.ValueChanged+=(_,_)=>rateText.Text="Live bitrate   "+(SelectedRate==0?"Auto":SelectedRate+" Mbps");
        bitrate.AccessibleDescription="Slide left for Auto, or choose 2 to 40 Mbps";
        resolution.Items.AddRange(["720p   /   30 FPS","1080p   /   30 FPS","720p   /   60 FPS","1080p   /   60 FPS"]);
        quality.Controls.Add(resolution,0,1);quality.Controls.Add(bitrate,1,1);quality.Controls.Add(apply,2,1);
        resolution.SelectedIndex=0;
        QualityIdle();
        apply.Click+=async(_,_)=>{
            var source=rx;
            if(source?.Current==null)return;
            pending=true;pendingAt=Environment.TickCount64;apply.Enabled=false;
            qualityNote.Text="Waiting for phone confirmation";
            try{await source.SetQuality(resolution.SelectedIndex%2==0?720:1080,SelectedRate,resolution.SelectedIndex>=2?60:30);}
            catch(Exception e) when(e is IOException or OperationCanceledException or ObjectDisposedException){
                if(source==rx){pending=false;apply.Enabled=true;qualityNote.Text="Could not apply. Check the connection.";}
            }
        };
        routes.SelectedIndexChanged+=(_,_)=>phoneAddress.Visible=routes.SelectedItem is Route {Serial:null};
        routes.AccessibleName="Connection";phoneAddress.AccessibleName="Phone WiFi address";
        resolution.AccessibleName="Resolution and stream frame rate";bitrate.AccessibleName="Live video bitrate";
        view.Paint+=(_,e)=>{
            if(studio.Value.Values[60]==0 || showingQR || view.Image is not Image img)return;
            var area=PreviewBounds(img);
            using var guide=new Pen(Color.FromArgb(175,Teal),2){DashStyle=System.Drawing.Drawing2D.DashStyle.Dash};
            e.Graphics.DrawLine(guide,area.Left,area.Y+area.Height*.36f,area.Right,area.Y+area.Height*.36f);
        };
        view.MouseClick+=async(_,e)=>{
            if(e.Button!=MouseButtons.Left || showingQR || rx is not {IsLive:true} source || view.Image is not Image img)return;
            var area=PreviewBounds(img);
            if(!area.Contains(e.Location))return;
            if(!source.Smart){await CameraCommand(3);return;}
            var v=studio.Value.Values;
            double x=(e.X-area.X)/area.Width,y=(e.Y-area.Y)/area.Height;
            if(v[15]!=0){status.Text="Stop scrolling before choosing focus.";return;}
            if(v[14]!=0)x=1-x;
            double fraction=100d/studio.ViewZoom;
            x=fraction*x+(1-fraction)*(100+studio.ViewX)/200;
            y=fraction*y+(1-fraction)*(100+studio.ViewY)/200;
            try{await source.FocusAt(x,y);}
            catch(Exception){status.Text="Focus unavailable. Check the phone connection.";}
        };
        view.AccessibleName="Live phone preview. Click to focus.";state.AccessibleName="Stream status";
        orientationButton.Enabled=focusButton.Enabled=false;
        orientationButton.Click+=async(_,_)=>await CameraCommand((rx!.Flags&1)==0?2:1);
        focusButton.Click+=async(_,_)=>await CameraCommand(3);
        preferences.Click+=(_,_)=>Settings();
        flashButton.Enabled=false;
        flashButton.Click+=async(_,_)=>await CameraCommand((rx!.Flags&16)==0?4:5);
        pin.Click+=(_,_)=>StudioTheme.Show(this,"On the phone, choose Manual pairing and enter this fingerprint.\n\n"+
            string.Join("  ",id.Pin[..32].Chunk(4).Select(c=>new string(c)))+
            "\n\nPress Start on the phone. Check that the confirmation on both screens matches before accepting.","Verify your PC");
        connect.Click+=async(_,_)=>{autoArmed=false;if(rx==null){if(routes.SelectedItem==null)Settings();else await Open();}else Stop();};
        refresh.Click+=async(_,_)=>{autoArmed=false;if(rx!=null)Stop();await Discover(false);};
        forget.Click+=(_,_)=>{
            if(StudioTheme.Show(this,"Remove the trusted phone and stop video?","Forget phone",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            Stop();id.Forget();Idle();
        };
        var menu=new ContextMenuStrip{BackColor=Card,ForeColor=Ink,ShowImageMargin=true,Renderer=new DarkTray()};
        menu.Items.Add("Show AlphaCam",null,(_,_)=>Restore());
        micMenuItem=new ToolStripMenuItem("Mute phone mic on PC"){Checked=mute,CheckOnClick=false,ForeColor=Ink};
        micMenuItem.Click+=(_,_)=>{
            mute=!mute;
            micMenuItem.Checked=mute;
            try{Preferences.Save(mute,reduce,bridge,Preferences.Flag(8),limit);}catch(IOException){}
            SyncPreferences();
        };
        menu.Items.Add(micMenuItem);
        powerMenuItem=new ToolStripMenuItem("Low-power standby in tray"){Checked=true,Enabled=false,ForeColor=Quiet};
        menu.Items.Add(powerMenuItem);
        menu.Items.Add("Stop camera",null,(_,_)=>Stop());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit",null,(_,_)=>{exiting=true;Close();});
        tray.ContextMenuStrip=menu;tray.DoubleClick+=(_,_)=>Restore();tray.Visible=true;
        showWait=ThreadPool.RegisterWaitForSingleObject(showSignal,(_,_)=>{
            if(!IsDisposed && IsHandleCreated)BeginInvoke(Restore);
        },null,Timeout.Infinite,false);
        SystemEvents.SessionSwitch+=OnLock;
        NetworkChange.NetworkAddressChanged+=OnNetworkChanged;
        FormClosing+=(_,e)=>{
            if(!exiting && e.CloseReason==CloseReason.UserClosing){
                e.Cancel=true;
                HideToTray();
                return;
            }
            showWait?.Unregister(showSignal);
            NetworkChange.NetworkAddressChanged-=OnNetworkChanged;
            SystemEvents.SessionSwitch-=OnLock;tick.Stop();Stop();tray.Visible=false;tray.Dispose();
        };
        FormClosed+=(_,_)=>{showSignal.Dispose();id.Dispose();frames.Dispose();};
        Shown+=async(_,_)=>{
            if(startHidden){startHidden=false;HideToTray();}
            bool discover=!autoUsb && (autoLan || (id.Peer!=null && Preferences.Flag(8)));
            autoArmed=discover;Idle();
            if(discover)await AutoOpen();
            else await Discover(autoUsb);
        };
        tick.Tick+=async(_,_)=>{
            long due=Interlocked.Read(ref changedNetwork);
            if(due!=0 && due<=Environment.TickCount64 && !locked && !opening && !inSettings && rx?.Connected!=true &&
                Interlocked.CompareExchange(ref changedNetwork,0,due)==due && autoArmed && usb==null && id.Peer!=null){
                Stop();autoArmed=true;nextScan=0;
            }
            if(rx==null && autoArmed && !locked && !opening && !inSettings && Environment.TickCount64>=nextScan)await AutoOpen();
            UpdateImage();
        };tick.Start();
        Resize+=(_,_)=>{
            if(WindowState==FormWindowState.Minimized)ReleasePreviewMemory();
            SyncPreferences();
        };
    }
    void ReleasePreviewMemory(){
        Interlocked.Exchange(ref next,null)?.Dispose();
        if(!showingQR && view.Image!=null)SetImage(null);
        rx?.TrimMemory();
    }
    void HideToTray(){
        ReleasePreviewMemory();
        Hide();
        if(rx!=null){rx.PreviewEnabled=false;rx.LowPower=!rx.Connected;}
        tick.Interval=500;
        tray.Text=rx?.IsLive==true?"AlphaCam   •   Live in tray":"AlphaCam   •   Ready in tray";
    }
    sealed class DarkTray:ToolStripProfessionalRenderer {
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
            using var fill=new SolidBrush(e.Item.Selected?Color.FromArgb(39,68,76):Card);
            e.Graphics.FillRectangle(fill,new Rectangle(Point.Empty,e.Item.Size));
        }
    }
    void Restore(){
        Show();
        WindowState=FormWindowState.Normal;
        if(rx!=null){rx.LowPower=!rx.Connected;}
        SyncPreferences();
        Activate();
    }
    async Task AutoOpen(){
        nextScan=Environment.TickCount64+5000;
        await Discover(false,true);
        if(!autoArmed || locked || inSettings || IsDisposed || rx!=null)return;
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
            (SelectedRate)==q.Mbps;
        if(pending && !match){
            if(Environment.TickCount64-pendingAt<6000)return;
            pending=false;apply.Enabled=true;displayed=null;
            qualityNote.Text="Phone kept its previous settings";return;
        }
        if(!pending && q==displayed)return;
        if(pending || displayed==null || displayed.Height!=q.Height || displayed.Fps!=q.Fps || displayed.Mbps!=q.Mbps){
            resolution.SelectedIndex=(q.Height==720?0:1)+(q.Fps==60?2:0);
            bitrate.Value=Math.Clamp(q.Mbps,1,40);
        }
        displayed=q;pending=false;apply.Enabled=resolution.Enabled=bitrate.Enabled=true;
        qualityNote.Text=$"Phone   /   {q.Height}p {q.Fps} FPS     •     Target   {q.Target/1e6:F1} Mbps"+
            (q.Mbps==0?"    •    Auto":q.Target!=q.Mbps*1000000?"    •    Limited by phone":"    •    Manual");
    }
    void Idle(){
        QualityIdle();
        stage.Text="Ready when you are";stage.Visible=true;
        state.Text="Ready to connect";
        status.Text="Choose your connection in Settings, then start the receiver.";
        help.Text=id.Peer!=null?"Choose Ethernet for WiFi or USB for a cable. Start the receiver, then tap Start on your phone.":"Choose a connection and start the receiver. Scan the QR on your phone, then tap Start.";
        forget.Enabled=id.Peer!=null;
        using var key=Registry.CurrentUser.OpenSubKey(@"Software\Classes\CLSID\{746FE98D-B912-4F26-B29E-03F6B0EBA247}\InprocServer32");
        output.Text=File.Exists(key?.GetValue(null) as string)?"Output    /    AlphaCam      •      VCam input    /    AlphaCam      •      Exit from the tray to stop video":"Camera is not registered. Run Register camera from the Windows folder.";
    }
    async Task Discover(bool auto,bool lanOnly=false){
        connect.Enabled=refresh.Enabled=false;
        var prevRoute=routes.SelectedItem as Route;
        string prevIp=phoneAddress.Text;
        routes.Items.Clear();
        List<(string id,string state)> devices=[];
        try{if(!lanOnly)devices=await Task.Run(Usb.Devices);}
        catch{status.Text="USB needs Android Platform Tools. WiFi is available without ADB.";}
        if(IsDisposed)return;
        foreach(var d in devices.Where(d=>d.state=="device"))
            routes.Items.Add(new Route(devices.Count==1?"USB   /   Android phone":"USB   /   "+d.id,IPAddress.Loopback,d.id));
        if(devices.Any(d=>d.state!="device"))status.Text="Unlock the phone, allow USB debugging, then refresh.";
        if(devices.Count==0&&!lanOnly)status.Text="No USB phone found. Check the cable or select a WiFi address.";
        if(IsDisposed)return;
        foreach(var nic in NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211).OrderByDescending(n=>n.GetIPProperties().GatewayAddresses.Any(g=>g.Address.AddressFamily==AddressFamily.InterNetwork)).ThenByDescending(n=>n.NetworkInterfaceType==NetworkInterfaceType.Ethernet)){
            foreach(var entry in nic.GetIPProperties().UnicastAddresses.Where(a=>a.Address.AddressFamily==AddressFamily.InterNetwork)){
                byte[] a=entry.Address.GetAddressBytes();
                if(a[0]==10 || a[0]==192 && a[1]==168 || a[0]==172 && a[1]>=16 && a[1]<=31)
                    routes.Items.Add(new Route((nic.NetworkInterfaceType==NetworkInterfaceType.Ethernet?"Ethernet":"WiFi")+"   /   "+entry.Address,entry.Address,null,entry.IPv4Mask));
            }
        }
        if(routes.Items.Count>0){
            var match=prevRoute==null?null:routes.Items.Cast<Route>().FirstOrDefault(r=>
                prevRoute.Serial!=null?r.Serial==prevRoute.Serial:r.Serial==null && r.Address.Equals(prevRoute.Address));
            if(match!=null)routes.SelectedItem=match;
            else if(devices.Count<2)routes.SelectedIndex=0;
        }
        if(!lanOnly && prevRoute!=null && routes.SelectedItem is Route {Serial:null} && prevRoute.Serial==null)
            phoneAddress.Text=prevIp;
        else if(lanOnly)phoneAddress.Text=prevIp;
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
            },code=> !IsDisposed && (bool)Invoke(()=>run==epoch && StudioTheme.Show(this,
                "Does your phone show  "+code+"  ?\nOnly approve a match.","Pair AlphaCam",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes),
                img=>{if(run!=epoch){img?.Dispose();return;}Interlocked.Exchange(ref next,img)?.Dispose();Interlocked.Exchange(ref lastImage,img==null?0:Environment.TickCount64);},target,r.Mask,reduce,bridge,mute,limit,studio);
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
            }else stage.Text="Tap Start on your phone";
        }catch(Exception e){bool retry=autoArmed;Stop();autoArmed=retry;state.Text=e.Message;}
        finally{opening=false;refresh.Enabled=connect.Enabled=true;if(rx==null)routes.Enabled=true;}
    }
    RectangleF PreviewBounds(Image image){
        float scale=Math.Min((float)view.ClientSize.Width/image.Width,(float)view.ClientSize.Height/image.Height);
        float w=image.Width*scale,h=image.Height*scale;
        return new((view.ClientSize.Width-w)/2,(view.ClientSize.Height-h)/2,w,h);
    }
    void SetImage(Bitmap? b){
        var old=view.Image;view.Image=b;
        if(b!=null && !showingQR && rx!=null && old is Bitmap bitmap)rx.Recycle(bitmap);
        else old?.Dispose();
        stage.Visible=b==null;
    }
    void UpdateImage(){
        bool hidden=!Visible || WindowState==FormWindowState.Minimized;
        if(rx!=null)rx.LowPower=!rx.Connected && studio.Status!=2;
        int delay=hidden?(rx?.Connected==true?250:700):rx?.Media==2?200:rx?.IsLive==true && limit!=0 ? (limit>=60?15:limit>=30?30:60):220;
        if(tick.Interval!=delay)tick.Interval=delay;
        if(rx==null)return;
        if(micMenuItem!=null && micMenuItem.Checked!=mute)micMenuItem.Checked=mute;
        if(hidden){
            var stale=Interlocked.Exchange(ref next,null);stale?.Dispose();
            var trayIdle=rx.IsLive?(rx.LowPower?"AlphaCam   •   Low-power on "+link:"AlphaCam   •   Live on "+link):"AlphaCam   •   Waiting in tray";
            if(tray.Text!=trayIdle)tray.Text=trayIdle;
            return;
        }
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
        focusButton.Enabled=orientationButton.Enabled && ((rx.Flags&4)!=0 || (rx.Smart && (rx.Flags&2)!=0));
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
        var caption=!live?link+"    /    Receiver ready":link+(rx.Media==2?"    /    Mic only":"    /    H.264")+(rx.Media!=0?"    /    Opus 48 kHz mono    /    "+(mute?"Muted on PC":rx.Sound?.Route):"    /    Video only");
        if(studio.Note.Length>0)caption=(live?(rx.Media==0?"Video only":mute?"Mic muted on PC":"Mic active")+"   /   ":"")+studio.Note;
        if(studio.Status==2)caption="●  REC     "+caption;
        if(status.Text!=caption)status.Text=caption;
        var trayMessage=live?"AlphaCam   •   Live on "+link:"AlphaCam   •   Waiting for phone";
        if(tray.Text!=trayMessage)tray.Text=trayMessage;
        var b=Interlocked.Exchange(ref next,null);
        if(Environment.TickCount64-Interlocked.Read(ref lastImage)>400){
            b?.Dispose();if(view.Image!=null)SetImage(null);stage.Text=!live?"Tap Start on your phone":rx.Media!=2?"Preview off":mute?"Microphone muted":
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
