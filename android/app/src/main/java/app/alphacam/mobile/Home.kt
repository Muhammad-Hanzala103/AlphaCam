package app.alphacam.mobile

import android.Manifest
import android.app.AlertDialog
import android.content.Intent
import android.content.pm.ActivityInfo
import android.content.res.Configuration
import android.content.pm.PackageManager
import android.graphics.*
import android.graphics.drawable.GradientDrawable
import android.os.*
import android.view.*
import android.widget.*
import android.text.InputType
import java.util.Locale

class Home : ScannerActivity() {
    private val ui = Handler(Looper.getMainLooper())
    private val dark = Color.rgb(12,21,28)
    private val teal = Color.rgb(89,227,195)
    private val card = Color.rgb(32,48,57)
    private lateinit var root: LinearLayout
    private lateinit var stage: FrameLayout
    private lateinit var scroll: ScrollView
    private lateinit var portrait: Button
    private lateinit var landscape: Button
    private var vertical = false
    private lateinit var video: TextureView
    private lateinit var audioPanel: LinearLayout
    private lateinit var meterText: TextView
    private lateinit var meter: ProgressBar
    private lateinit var info: TextView
    private lateinit var detail: TextView
    private lateinit var address: TextView
    private lateinit var panel: LinearLayout
    private lateinit var start: Button
    private lateinit var settingsButton: Button
    private var streaming=false
    private lateinit var usb: Button
    private lateinit var wifi: Button
    private lateinit var lens: Button
    private lateinit var flash: Button
    private lateinit var mode: Button
    private lateinit var rate: Button
    private lateinit var qr: Button
    private lateinit var pair: Button
    private lateinit var dim: Button
    private lateinit var forget: Button
    private var wasScanning=false
    private var dimmed = false
    private var onScreen = false
    private var lan = false
    private var phoneIp = ""
    private var nextLookup = 0L
    private var ticket=0L
    private var displayedMode=0
    private val restart = Runnable {
        if(onScreen && Capture.current==null && scanner==null && Capture.choice.mode==0) startStream()
    }
    private fun startStream(){
        ui.removeCallbacks(restart)
        ticket=Capture.choice.arm()
        request(1)
    }
    private val heading by lazy { Typeface.createFromAsset(assets,"fonts/Heading.ttf") }
    private val body by lazy { Typeface.createFromAsset(assets,"fonts/Body.ttf") }
    private val strong by lazy { Typeface.createFromAsset(assets,"fonts/Strong.ttf") }
    private var sheet:AlertDialog?=null
    private fun styleText(v:View) {
        if(v is TextView) v.typeface=when{
            v !is Button && v.textSize>=android.util.TypedValue.applyDimension(
                android.util.TypedValue.COMPLEX_UNIT_SP,17f,resources.displayMetrics) -> heading
            v is Button -> strong
            else -> body
        }
        if(v is ViewGroup) for(i in 0 until v.childCount)styleText(v.getChildAt(i))
    }
    private fun AlertDialog.Builder.openDark():AlertDialog {
        val dialog=show()
        dialog.window?.let {
            it.setBackgroundDrawable(android.graphics.drawable.ColorDrawable(dark))
            styleText(it.decorView)
        }
        return dialog
    }
    private fun px(n:Int)=(n*resources.displayMetrics.density).toInt()
    private fun label(text:String, size:Int, color:Int=Color.WHITE) = TextView(this).also {
        it.text=text; it.textSize=size.toFloat(); it.setTextColor(color)
        it.setPadding(px(6),px(2),px(6),px(2));panel.addView(it)
    }
    private fun shade(b:Button, active:Boolean) {
        b.background=GradientDrawable().apply {cornerRadius=px(11).toFloat();setColor(if(active)teal else card)}
        b.setTextColor(if(active)dark else Color.WHITE)
        b.isSelected=active
    }
    private fun action(name:String, primary:Boolean=false, run:()->Unit)=Button(this).apply{
        text=name; minHeight=px(48); isAllCaps=false; textSize=14f; minWidth=0; setPadding(4,0,4,0)
        shade(this,primary);setOnClickListener{run()}
    }
    private fun row(vararg items:Button) {
        val line=LinearLayout(this)
        items.forEach{b->line.addView(b,LinearLayout.LayoutParams(0,-2,1f).apply{setMargins(px(3),px(3),px(3),px(3))})}
        panel.addView(line)
    }
    override fun onCreate(savedInstanceState:Bundle?) {
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_SECURE)
        window.setBackgroundDrawable(android.graphics.drawable.ColorDrawable(dark))
        if(Capture.current==null){
            val prefs=getSharedPreferences("video",0)
            // Only an explicit choice on the phone can authorize the next stream.
            if(savedInstanceState==null)Capture.choice.select(0)
            if(prefs.contains("sendMode"))prefs.edit().remove("sendMode").apply()
            Capture.boost=prefs.getBoolean("voiceBoost",true)
        }
        if(Capture.peer==null) Capture.peer=Pairing.load(this)
        if(Capture.current==null && getSharedPreferences("video",0).getBoolean("preferWifi",true))Capture.peer?.ip="LAN"
        lan=Capture.peer?.ip?.let{it!="127.0.0.1"}?:true
        if(Capture.peer!=null && Capture.current==null)Capture.status="Paired   •   Select your link and tap Start"
        vertical=getSharedPreferences("video",0).getBoolean("portrait",false)
        root=LinearLayout(this).apply{
            setBackgroundColor(dark)
            setPadding(px(12),px(6),px(12),px(6))
            if(Build.VERSION.SDK_INT>=35)setOnApplyWindowInsetsListener{view,insets->
                val bars=insets.getInsets(WindowInsets.Type.systemBars() or WindowInsets.Type.displayCutout())
                view.setPadding(px(12)+bars.left,px(6)+bars.top,px(12)+bars.right,px(6)+bars.bottom)
                insets
            }
        }
        stage=FrameLayout(this).apply{setBackgroundColor(Color.BLACK)}
        video=object:TextureView(this){
            private var u=.5f
            private var v=.5f
            override fun onTouchEvent(e:MotionEvent):Boolean{
                if(e.action==MotionEvent.ACTION_UP && width>0 && height>0){
                    u=(e.x/width).coerceIn(0f,1f);v=(e.y/height).coerceIn(0f,1f)
                    performClick()
                }
                return true
            }
            override fun performClick():Boolean{
                super.performClick()
                brightness(false);Capture.current?.focus(u,v)
                u=.5f;v=.5f
                return true
            }
        }.apply{isClickable=true;contentDescription="Camera preview. Tap to focus in normal video."}
        stage.addView(video)
        audioPanel=LinearLayout(this).apply{
            orientation=LinearLayout.VERTICAL;gravity=Gravity.CENTER
            setBackgroundColor(dark);setPadding(px(24),px(8),px(24),px(8))
            visibility=View.GONE
        }
        audioPanel.addView(TextView(this).apply{setText(R.string.phone_microphone);textSize=23f;setTextColor(teal)})
        meter=ProgressBar(this,null,android.R.attr.progressBarStyleHorizontal).apply{
            max=72;progressTintList=android.content.res.ColorStateList.valueOf(teal)
            contentDescription="Microphone peak level"
        }
        audioPanel.addView(meter,LinearLayout.LayoutParams(-1,px(42)))
        meterText=TextView(this).apply{textSize=15f;gravity=Gravity.CENTER;setTextColor(Color.WHITE)}
        audioPanel.addView(meterText)
        stage.addView(audioPanel,FrameLayout.LayoutParams(-1,-1))
        stage.addOnLayoutChangeListener{_,l,t,r,b,_,_,_,_->
            sizePreview(r-l,b-t)
        }
        video.surfaceTextureListener=object:TextureView.SurfaceTextureListener{
            override fun onSurfaceTextureAvailable(s:SurfaceTexture,w:Int,h:Int){ Capture.texture=s;orientPreview(w,h) }
            override fun onSurfaceTextureSizeChanged(s:SurfaceTexture,w:Int,h:Int){orientPreview(w,h)}
            override fun onSurfaceTextureUpdated(s:SurfaceTexture){}
            override fun onSurfaceTextureDestroyed(s:SurfaceTexture):Boolean {
                Capture.texture=null;releaseScanner()
                if(Capture.current?.media!=2)Capture.current?.finishFromScreen(false)
                return true
            }
        }
        stage.setOnClickListener{brightness(false)}
        root.addView(stage,LinearLayout.LayoutParams(0,-1,1f))
        scroll=ScrollView(this)
        root.addView(scroll,LinearLayout.LayoutParams(px(306),-1))
        panel=LinearLayout(this).apply{orientation=LinearLayout.VERTICAL;setPadding(px(10),0,0,0)}
        scroll.addView(panel)
        label("AlphaCam",22).typeface=Typeface.DEFAULT_BOLD
        info=label("",14,teal).apply{minLines=2}
        usb=action("USB"){choose(false)}
        wifi=action("WiFi"){choose(true)}
        address=TextView(this).apply{setTextColor(Color.LTGRAY);textSize=14f}
        start=action("Start video",true){
            if(Capture.current!=null)halt(true)
            else if(displayedMode==Capture.choice.mode)startStream()
        }
        row(start,action("Stop"){halt(false)})
        lens=action("Use front"){
            val live=Capture.current!=null
            if(live)halt(false)
            Capture.front=!Capture.front
            if(live)ui.postDelayed(restart,750)
        }
        mode=action("Resolution"){qualityDialog()}
        rate=action("Bitrate"){qualityDialog()}
        landscape=action("Landscape"){selectOrientation(false)}
        portrait=action("Portrait"){selectOrientation(true)}
        qr=action("Scan PC QR"){sheet?.dismiss();if(scanner!=null)halt(false) else request(2)}
        pair=action("Manual pairing"){sheet?.dismiss();manual()}
        settingsButton=action("Settings"){settings()}
        flash=action("Flash off"){Capture.current?.let{it.light(!it.lit)}}
        row(settingsButton,action("Camera"){studio()})
        dim=action("Dim screen"){brightness(!dimmed)}
        forget=action("Forget PC"){
            AlertDialog.Builder(this).setTitle("Forget the paired PC?").setMessage("Also select Forget phone on Windows.")
                .setNegativeButton("Cancel",null).setPositiveButton("Forget"){_,_->
                    halt(false);Capture.peer=null;getSharedPreferences("pair",0).edit().clear().apply()
                    Capture.status="Scan the PC QR to pair"
                }.openDark()
        }
        panel.addView(qr,LinearLayout.LayoutParams(-1,-2))
        detail=TextView(this).apply{setTextColor(Color.LTGRAY);textSize=13f}
        setContentView(root)
        styleText(root)
        selectButtons()
        selectOrientation(vertical)
        ui.post(refresh)
    }
    private fun selectOrientation(tall:Boolean) {
        if(scanner!=null)return
        vertical=tall
        getSharedPreferences("video",0).edit().putBoolean("portrait",tall).apply()
        requestedOrientation=if(tall)ActivityInfo.SCREEN_ORIENTATION_PORTRAIT else ActivityInfo.SCREEN_ORIENTATION_LANDSCAPE
        shade(portrait,tall);shade(landscape,!tall)
        Capture.portrait=tall
        // Keep the same TextureView and capture session while the window turns.
        root.orientation=if(tall)LinearLayout.VERTICAL else LinearLayout.HORIZONTAL
        stage.layoutParams=if(tall)LinearLayout.LayoutParams(-1,0,1f) else LinearLayout.LayoutParams(0,-1,1f)
        val controlsHeight=minOf(px(290),resources.displayMetrics.heightPixels*43/100)
        scroll.layoutParams=if(tall)LinearLayout.LayoutParams(-1,controlsHeight) else LinearLayout.LayoutParams(px(306),-1)
        panel.setPadding(if(tall)0 else px(10),if(tall)px(4) else 0,0,0)
        scroll.scrollTo(0,0)
        stage.post{sizePreview(stage.width,stage.height)}
    }
    override fun onConfigurationChanged(newConfig:Configuration){
        super.onConfigurationChanged(newConfig)
        if(!::portrait.isInitialized)return
        if(vertical)scroll.layoutParams=LinearLayout.LayoutParams(-1,minOf(px(290),resources.displayMetrics.heightPixels*43/100))
        stage.post{sizePreview(stage.width,stage.height)}
    }
    private fun sizePreview(availableW:Int,availableH:Int) {
        if(availableW<=0||availableH<=0)return
        val x=if(vertical)9 else 16
        val y=if(vertical)16 else 9
        val w=minOf(availableW,availableH*x/y)
        val h=w*y/x
        if(video.layoutParams.width!=w||video.layoutParams.height!=h)
            video.layoutParams=FrameLayout.LayoutParams(w,h,Gravity.CENTER)
        orientPreview(w,h)
    }
    private fun orientPreview(width:Int,height:Int){
        if(width<=0||height<=0)return
        val w=width.toFloat();val h=height.toFloat()
        val transform=Matrix()
        // Camera2 TextureView already applies the sensor transform. Undo only
        // the display turn, mapping corners to preserve the selected aspect.
        if(!vertical && scanner==null){
            val source=floatArrayOf(0f,0f,w,0f,w,h,0f,h)
            val target=floatArrayOf(0f,h,0f,0f,w,0f,w,h)
            transform.setPolyToPoly(source,0,target,0,4)
        }
        video.setTransform(transform)
    }
    private var tracker:LookTracker?=null
    private var trackingTick=object:Runnable{
        override fun run(){
            val link=Capture.current
            val v=link?.effects?.values
            if(!onScreen || link==null || v==null || !link.effects.extended || Capture.choice.mode==2 ||
                (v[51]!=2 && v[55]==0 && v[56]==0 && v[57]==0 && v[58]==0 && v[59]==0 && v[61]==0)){
                link?.effects?.detectorWarning=false
                tracker?.close();tracker=null
                return
            }
            if(tracker==null)tracker=LookTracker()
            if(scanner==null && link.ready)tracker?.sample(video,link,vertical)
            ui.postDelayed(this,65)
        }
    }
    private val sceneMeter by lazy { SceneMeter() }
    private var portraitWorker:Portrait?=null
    private val portraitTick=object:Runnable{
        override fun run(){
            if(!onScreen)return
            val link=Capture.current?.effects
            val values=link?.values
            if(values!=null && values[1]==1 && (values[0] in 1..5 || values[2]>0)){
                if(portraitWorker==null)portraitWorker=Portrait()
                portraitWorker?.sample(video,link,scanner==null && Capture.choice.mode!=2)
                ui.postDelayed(this,if(values[54]==2)42 else 70)
            }else{
                portraitWorker?.close()
                portraitWorker=null
            }
        }
    }

    private val sliderGuides by lazy {
        assets.open("sliders.txt").bufferedReader().use{SliderGuide.read(it.readLines())}
    }
    private val effectHelp by lazy {assets.open("effects.txt").bufferedReader().use{it.readLines()}}
    private fun studio(first:Int=4){
        val link=Capture.current?.effects?:StudioLink(this,true)
        val extended=link.offline || !link.connected || link.extended
        val box=LinearLayout(this).apply{orientation=LinearLayout.VERTICAL;setPadding(px(20),px(6),px(20),px(12))}
        val tabs=RadioGroup(this).apply{orientation=RadioGroup.HORIZONTAL}
        val items=LinearLayout(this).apply{orientation=LinearLayout.VERTICAL}
        val message=TextView(this).apply{setTextColor(teal);textSize=14f}
        val update=mutableListOf<(IntArray)->Unit>()
        fun button(name:String,run:()->Unit){
            items.addView(action(name,run=run).apply{minHeight=px(48)})
        }
        fun page(tab:Int){
            items.removeAllViews();update.clear()

            if(tab==2)StudioLink.voices.forEachIndexed{i,name->button(name){link.update(-1,i)}}
            if(tab==3 && link.connected && link.recording in 1..2){
                button("Start recording on PC"){link.update(-2,1)}
                button("Stop recording"){link.update(-2,0)}
            }
            val indices=when(tab){
                0->listOf(0,3,2,1)+(if(extended)listOf(54,55) else emptyList())+listOf(4,5,6,7,44)
                4->listOf(51,50,49,56,13,52,53,57,58,59,60,61)
                1->listOf(48,49)+(8..19).toList()+listOf(42,43,45,46,47)
                5->emptyList()
                2->(20..34).toList()
                else->(35..41).toList()
            }
            if(tab==4 || tab==5){
                button("Original camera  ·  Reset effects"){link.update(-3,0)}
                if(tab==4)button("Full frame  ·  Turn off zoom"){link.update(-5,0)}
                if(tab==5)StudioLink.scenes.forEachIndexed{i,name->button(name){link.update(-4,i)}}
            }
            for(i in indices){
                val d=StudioLink.dials[i]
                val group=LinearLayout(this).apply{
                    orientation=LinearLayout.VERTICAL
                    setPadding(px(12),px(6),px(12),px(10))
                    background=GradientDrawable().apply{cornerRadius=px(12).toFloat();setColor(card)}
                }
                items.addView(group,LinearLayout.LayoutParams(-1,-2).apply{topMargin=px(10)})
                val label=TextView(this).apply{
                    text=d.label;textSize=16f;setTextColor(Color.WHITE)
                    setPadding(0,px(4),px(6),px(4))
                }
                val guide=sliderGuides[i]
                val readout=TextView(this).apply{
                    textSize=15f;setTextColor(teal);gravity=Gravity.END
                    maxWidth=px(110);setPadding(0,0,px(4),0)
                }
                val options=d.options?.split('|')
                val line=LinearLayout(this)
                line.gravity=Gravity.CENTER_VERTICAL
                line.addView(label,LinearLayout.LayoutParams(0,-2,1f))
                if(guide!=null)line.addView(readout,LinearLayout.LayoutParams(-2,-2))
                line.addView(action("?"){
                    AlertDialog.Builder(this).setTitle(d.label).setMessage(effectHelp[i])
                        .setPositiveButton("OK",null).openDark()
                }.apply{contentDescription="About "+d.label},LinearLayout.LayoutParams(px(48),px(48)))
                group.addView(line,LinearLayout.LayoutParams(-1,-2))
                val boolean=d.min==0 && d.max==1 && options==null
                if(options!=null || boolean){
                    val choice=action("Choose"){
                        val names=options?:listOf("Off","On")
                        AlertDialog.Builder(this).setTitle(d.label)
                            .setSingleChoiceItems(names.toTypedArray(),link.values?.get(i)?:d.initial){dialog,n->
                                link.update(i,n);dialog.dismiss()
                            }.openDark()
                    }
                    if(boolean){
                        val toggle=CheckBox(this).apply{
                            minHeight=px(48);contentDescription=d.label
                            setOnClickListener{link.update(i,if(isChecked)1 else 0)}
                        }
                        update.add{v->toggle.isChecked=v[i]!=0;toggle.text=if(toggle.isChecked)"On" else "Off"}
                        group.addView(toggle)
                    }else{
                        update.add{v->choice.text=options!![v[i]];choice.contentDescription=d.label+", "+choice.text}
                        group.addView(choice)
                    }
                }else{
                    val info=requireNotNull(guide)
                    group.addView(TextView(this).apply{
                        text=info.hint;textSize=14f;setTextColor(Color.rgb(194,213,221))
                    })
                    val slider=SeekBar(this).apply{
                        id=View.generateViewId()
                        min=d.min;max=d.max;minimumHeight=px(48)
                        contentDescription=d.label
                        keyProgressIncrement=1
                        progressTintList=android.content.res.ColorStateList.valueOf(teal)
                        thumbTintList=progressTintList
                    }
                    label.labelFor=slider.id
                    fun show(n:Int){
                        val value=info.format(n)
                        readout.text=value
                        if(Build.VERSION.SDK_INT>=30)slider.stateDescription=value
                        else slider.contentDescription=getString(R.string.dial_value,d.label,value)
                    }
                    var dragging=false
                    slider.setOnSeekBarChangeListener(object:SeekBar.OnSeekBarChangeListener{
                        override fun onStartTrackingTouch(s:SeekBar){dragging=true}
                        override fun onProgressChanged(s:SeekBar,p:Int,user:Boolean){
                            if(user){show(p);if(!dragging)link.update(i,p)}
                        }
                        override fun onStopTrackingTouch(s:SeekBar){dragging=false;link.update(i,s.progress)}
                    })
                    update.add{v->if(!dragging){show(v[i]);slider.progress=v[i]}}
                    group.addView(slider,LinearLayout.LayoutParams(-1,-2))
                    val ends=LinearLayout(this)
                    for(n in listOf(d.min,d.max)){
                        ends.addView(TextView(this).apply{
                            text=info.format(n);textSize=13f;setTextColor(Color.LTGRAY)
                            gravity=if(n==d.min)Gravity.START else Gravity.END
                        },LinearLayout.LayoutParams(0,-2,1f))
                    }
                    group.addView(ends)
                }
            }
            link.values?.let{v->update.forEach{it(v)}}
            styleText(items)
        }
        val names=listOf("Background","Picture","Voice","Record","Camera","Modes")
        for(i in if(extended)listOf(4,5,0,1,2,3) else listOf(0,1,2,3)){
            tabs.addView(RadioButton(this).apply{id=600+i;text=names[i];minHeight=px(48);textSize=14f})
        }
        val pages=ScrollView(this).apply{addView(items)}
        val strip=HorizontalScrollView(this).apply{addView(tabs)}
        box.addView(strip)
        box.addView(message);box.addView(pages,LinearLayout.LayoutParams(-1,0,1f))
        tabs.setOnCheckedChangeListener{_,id->
            page(id-600);pages.scrollTo(0,0)
            strip.post{
                val active=tabs.findViewById<RadioButton>(id)
                if(active!=null)strip.scrollTo((active.left+active.right-strip.width)/2,0)
            }
        }
        tabs.check(if(extended)600+first else tabs.getChildAt(0).id)
        val dialog=AlertDialog.Builder(this).setTitle("Camera controls")
            .setView(box).setNegativeButton("Done",null).openDark()
        dialog.window?.setLayout(-1,(resources.displayMetrics.heightPixels*.94).toInt())
        var last:IntArray?=null
        var canRecord=link.recording in 1..2
        val watch=object:Runnable{
            override fun run(){
                if(!dialog.isShowing)return
                if(if(link.offline)Capture.current!=null else Capture.current?.effects!==link){dialog.dismiss();return}
                if(canRecord!=(link.recording in 1..2)){
                    canRecord=link.recording in 1..2
                    if(tabs.checkedRadioButtonId==603)page(3)
                }
                val v=link.values
                if(v!=null && v!==last){last=v;update.forEach{it(v)}}
                val state=when(link.recording){
                    2->R.string.record_active
                    3->R.string.record_failed
                    1->R.string.record_allowed
                    else->R.string.record_locked
                }
                message.text=when{
                    !link.connected->"Saved on phone. Applies when you connect."
                    tabs.checkedRadioButtonId==603->getString(state)
                    else->"Connected  •  Changes apply on both devices"
                }
                ui.postDelayed(this,300)
            }
        }
        watch.run()
    }
    private fun settings(){
        val active=Capture.current
        val prefs=getSharedPreferences("video",0)
        val box=LinearLayout(this).apply{
            orientation=LinearLayout.VERTICAL
            setPadding(px(20),px(8),px(20),px(12))
        }
        fun textLine(s:String,heading:Boolean=false){
            box.addView(TextView(this).apply{
                text=s;textSize=if(heading)17f else 14f;setTextColor(if(heading)teal else Color.LTGRAY)
                setPadding(0,px(if(heading)14 else 4),0,px(5))
                // The Android 8 package uses the same source with minSdk 26.
                @Suppress("ObsoleteSdkInt")
                if(heading && Build.VERSION.SDK_INT>=28)isAccessibilityHeading=true
            })
        }
        fun attach(view:View){
            (view.parent as? ViewGroup)?.removeView(view)
            box.addView(view,LinearLayout.LayoutParams(-1,-2).apply{setMargins(0,px(4),0,px(4))})
        }
        fun duo(a:Button,b:Button){
            val line=LinearLayout(this).apply{orientation=LinearLayout.HORIZONTAL}
            for(button in listOf(a,b)){
                (button.parent as? ViewGroup)?.removeView(button)
                line.addView(button,LinearLayout.LayoutParams(0,-2,1f).apply{setMargins(px(3),0,px(3),0)})
            }
            attach(line)
        }
        textLine("Camera",true)
        attach(action("Autofocus, zoom and light",true){studio()})
        duo(action("Effects"){studio(0)},action("Modes"){studio(5)})
        duo(action("Audio"){studio(2)},action("Recording"){studio(3)})
        duo(mode,rate)
        duo(lens,flash)
        duo(landscape,portrait)
        if(active!=null && Capture.choice.mode!=2){
            attach(action("Refocus centre"){Capture.current?.focus(.5f,.5f)})
            textLine(if(active.highSpeed)"Tap focus needs 30 FPS on this lens." else "Tap the live picture to refocus.")
        }
        textLine("Connection",true)
        duo(wifi,usb)
        attach(address)
        attach(pair)
        textLine("Send to Windows",true)
        val send=RadioGroup(this)
        listOf("Video only","Video and microphone","Microphone only").forEachIndexed{i,s->
            send.addView(RadioButton(this).apply{id=300+i;text=s;minHeight=px(48);isEnabled=active==null})
        }
        send.check(300+Capture.choice.mode)
        box.addView(send)
        textLine(if(active!=null)"Stop streaming to change the microphone. "+(active.voice?.source?:"")
            else "Video only sends no sound. To share sound once, save a mic mode and tap Start mic or Start with mic. Pause, Stop, switching lenses or disconnecting turns the mic off.")
        val boost=CheckBox(this).apply{setText(R.string.voice_boost);isChecked=Capture.boost;minHeight=px(48)}
        box.addView(boost)
        textLine("48 kHz mono   /   Opus 320 kbps\nRequests a 24 bit stereo input. Uses the format available on this phone. Noise reduction is on Windows.")
        textLine("Startup and power",true)
        attach(dim)
        attach(detail)
        val prefer=CheckBox(this).apply{setText(R.string.prefer_wifi);isChecked=prefs.getBoolean("preferWifi",true);minHeight=px(48)}
        val dimStart=CheckBox(this).apply{setText(R.string.dim_screen);isChecked=prefs.getBoolean("dimStart",false);minHeight=px(48)}
        box.addView(prefer);box.addView(dimStart)
        textLine("On your PC enable automatic discovery in Settings. The phone stays in control of Start and Stop.")
        attach(forget)
        sheet=AlertDialog.Builder(this).setTitle("Settings").setView(ScrollView(this).apply{addView(box)})
            .setNegativeButton("Cancel",null).setPositiveButton("Save"){_,_->
                if(active==null && Capture.current==null){
                    ui.removeCallbacks(restart)
                    Capture.choice.select(send.checkedRadioButtonId-300)
                    showStartLabel(false,Capture.paused)
                }
                Capture.boost=boost.isChecked
                prefs.edit().putBoolean("voiceBoost",Capture.boost).putBoolean("preferWifi",prefer.isChecked).putBoolean("dimStart",dimStart.isChecked).apply()
                if(Capture.current!=null)brightness(dimStart.isChecked)
            }.openDark()
    }
    private fun qualityDialog(){
        val isUsb=!lan
        val session=Capture.current
        val box=LinearLayout(this).apply{
            orientation=LinearLayout.VERTICAL
            setPadding(px(22),px(8),px(22),px(4))
        }
        val sizes=RadioGroup(this).apply{orientation=RadioGroup.HORIZONTAL}
        fun option(h:Int)=RadioButton(this).apply{
            id=h
            text=if(h==720)"720p   HD" else "1080p   Full HD"
            textSize=15f
        }
        sizes.addView(option(720));sizes.addView(option(1080))
        val rates=RadioGroup(this).apply{orientation=RadioGroup.HORIZONTAL}
        for(f in intArrayOf(30,60))rates.addView(RadioButton(this).apply{id=f;text=getString(R.string.fps,f);textSize=15f})
        rates.check(Quality.fps(this,isUsb))
        val auto=CheckBox(this).apply{setText(R.string.auto_bitrate);textSize=15f}
        val bitrateTitle=TextView(this).apply{text=getString(R.string.bitrate_title);textSize=17f;setTextColor(Color.WHITE)}
        val guidance=TextView(this).apply{text=getString(R.string.bitrate_help);textSize=14f;setTextColor(Color.LTGRAY)}
        val value=TextView(this).apply{setTextColor(teal);textSize=16f}
        val slider=SeekBar(this).apply{min=2;max=40;keyProgressIncrement=1;contentDescription="Video bitrate in megabits per second"}
        val hint=TextView(this).apply{setTextColor(Color.LTGRAY);textSize=13f}
        listOf(sizes,rates,bitrateTitle,guidance,auto,value,slider,hint).forEach{box.addView(it)}
        fun update(){
            val height=sizes.checkedRadioButtonId
            val suggested=StreamPolicy.target(height,if(isUsb)1 else 0,0,0,0,rates.checkedRadioButtonId)/1000000.0
            slider.isEnabled=!auto.isChecked
            value.text=if(auto.isChecked && !isUsb)"Auto  •  Adjusts to movement" else if(auto.isChecked)getString(R.string.auto_mbps,suggested)
                else getString(R.string.target_mbps,slider.progress)
            if(Build.VERSION.SDK_INT>=30)slider.stateDescription=value.text
            val longSide=height*16/9
            val fps=rates.checkedRadioButtonId
            hint.text=getString(R.string.quality_hint,if(vertical)height else longSide,
                if(vertical)longSide else height,fps,getString(if(fps==60)R.string.high_speed_hint else R.string.low_light_hint))
        }
        fun load(height:Int){
            val saved=Quality.rate(this,isUsb,height)
            auto.isChecked=saved==0
            slider.progress=if(saved!=0)saved else if(height==720)12 else 24
            update()
        }
        sizes.check(Quality.height(this,isUsb))
        load(sizes.checkedRadioButtonId)
        sizes.setOnCheckedChangeListener{_,id->load(id)}
        rates.setOnCheckedChangeListener{_,_->update()}
        auto.setOnCheckedChangeListener{_,_->update()}
        slider.setOnSeekBarChangeListener(object:SeekBar.OnSeekBarChangeListener{
            override fun onProgressChanged(v:SeekBar,p:Int,user:Boolean){update()}
            override fun onStartTrackingTouch(v:SeekBar){}
            override fun onStopTrackingTouch(v:SeekBar){}
        })
        AlertDialog.Builder(this).setTitle(if(isUsb)"USB video" else "WiFi video")
            .setView(ScrollView(this).apply{addView(box)}).setNegativeButton("Cancel",null)
            .setPositiveButton("Apply"){_,_->
                val height=sizes.checkedRadioButtonId
                val target=if(auto.isChecked)0 else slider.progress
                if(session!=null && session===Capture.current)session.changeQuality(height,target,rates.checkedRadioButtonId)
                else if(Capture.current==null)Quality.save(this,isUsb,height,target,rates.checkedRadioButtonId)
            }.openDark()
    }
    private fun selectButtons(){shade(usb,!lan);shade(wifi,lan);if(Build.VERSION.SDK_INT<30)return;wifi.stateDescription=if(lan)"Selected" else "Available";usb.stateDescription=if(lan)"Available" else "Selected"}
    private fun choose(useWifi:Boolean){
        lan=useWifi;selectButtons()
        Capture.peer?.ip=if(lan)"LAN" else "127.0.0.1"
        Capture.status=if(Capture.peer==null)"Scan your PC QR to pair" else if(lan)"Select Ethernet on PC and tap Start" else "Select USB on PC and tap Start"
        nextLookup=0
    }
    private fun brightness(on:Boolean){
        dimmed=on
        window.attributes=window.attributes.apply{screenBrightness=if(on)0.03f else -1f}
        dim.text=if(on)"Brighten" else "Dim screen"
    }
    private fun halt(pause:Boolean){
        ui.removeCallbacks(restart);releaseScanner()
        Capture.choice.select(0)
        Capture.current?.finishFromScreen(pause)?:run{ Capture.paused=pause;Capture.status=if(pause)"Paused" else "Stopped" }
        showStartLabel(false,pause)
        brightness(false)
    }
    private val refresh=object:Runnable{
        override fun run(){
            val live=Capture.current!=null
            if(onScreen && scanner==null) Capture.current?.let{sceneMeter.read(video,it)}
            if(onScreen && tracker==null)trackingTick.run()
            if(onScreen && portraitWorker==null)portraitTick.run()
            if(!onScreen && portraitWorker!=null){portraitWorker?.close();portraitWorker=null}
            if(live && Capture.portrait!=vertical){
                Capture.current?.effects?.mask?.set(null)
                Capture.current?.effects?.tracking?.set(null)
                selectOrientation(Capture.portrait)
            }
            if(live!=streaming){
                streaming=live
                brightness(live && getSharedPreferences("video",0).getBoolean("dimStart",false))
            }
            val scanning=scanner!=null
            if(scanning!=wasScanning){wasScanning=scanning;orientPreview(video.width,video.height)}
            portrait.isEnabled=!scanning;landscape.isEnabled=!scanning
            val currentLan=Capture.peer?.ip?.let{it!="127.0.0.1"}?:lan
            if(currentLan!=lan){lan=currentLan;selectButtons();nextLookup=0}
            val state=StreamPolicy.state(if(live)1 else 0,if(Capture.paused)1 else 0,if(scanning)1 else 0,if(Capture.peer!=null)1 else 0)
            if(lan && SystemClock.elapsedRealtime()>=nextLookup){
                phoneIp=Pairing.wifi();nextLookup=SystemClock.elapsedRealtime()+4000
            }
            address.text=if(!lan)"USB   /   Data cable" else if(phoneIp.isEmpty())"Connect phone to WiFi" else "Phone IP   /   "+phoneIp
            val voice=Capture.current?.voice
            val db=voice?.meter?.peakDb?:-96
            val level=if(db<=-96)"Silent" else "$db dBFS"
            audioPanel.visibility=if(Capture.choice.mode==2 && !scanning)View.VISIBLE else View.GONE
            if(audioPanel.visibility==View.VISIBLE){
                meter.progress=(db+72).coerceIn(0,72)
                val gain=if(Capture.boost)"Voice boost on" else "Voice boost off"
                meterText.showText(if(voice==null)"Mic off   •   $gain\nFor calls, select CABLE Output in Windows"
                    else "$level   •   $gain\n${voice.source}\nFor calls, select CABLE Output in Windows")
            }
            info.showText(Capture.status+(if(Capture.current?.effects?.detectorWarning==true)"   •   Tracking unavailable" else "")+if(voice!=null && Capture.choice.mode==1)"   •   $level" else "")
            settingsButton.showText(if(Capture.current?.effects?.recording==2)"Settings   •   Recording" else if(live && Capture.current?.lit==true)"Settings   •   Flash on" else "Settings")
            settingsButton.isEnabled=!scanning
            val light=Capture.current
            val available=light?.ready==true && light.hasLight
            val active=light?.lit==true
            flash.isEnabled=available
            flash.alpha=if(available)1f else .55f
            flash.showText(if(active)"Flash on" else if(live && light?.ready==true && !available)"No flash" else "Flash off")
            flash.contentDescription=if(active)"Turn flash off" else if(available)"Turn flash on" else "Flash requires live video on a supported lens"
            if(flash.isSelected!=active)shade(flash,active)
            showStartLabel(state==3,state==2)
            start.isEnabled=!scanning
            qr.visibility=if(scanning || Capture.peer==null)View.VISIBLE else View.GONE
            qr.showText(if(scanning)"Cancel" else "Scan PC QR")
            val height=Quality.height(this@Home,!lan)
            val selected=Quality.rate(this@Home,!lan,height)
            mode.showText(height.toString()+"p   /   "+Quality.fps(this@Home,!lan)+" FPS")
            rate.showText(if(selected==0)"Bitrate  Auto" else "Bitrate  "+selected+" Mbps")
            mode.textSize=13f;rate.textSize=13f
            lens.showText(if(Capture.front)"Use rear" else "Use front")
            pair.visibility=if(Capture.peer==null)View.VISIBLE else View.GONE
            forget.visibility=if(Capture.peer!=null)View.VISIBLE else View.GONE
            for(b in listOf(usb,wifi,lens,mode,rate,qr,pair,forget)){
                b.isEnabled=when(b){qr->!live;lens->!scanning&&Capture.choice.mode!=2;mode,rate->!scanning&&(!live||Capture.current?.ready==true);else->!live&&!scanning}
                b.alpha=if(b.isEnabled)1f else 0.45f
            }
            val battery=getSystemService(BatteryManager::class.java).getIntProperty(BatteryManager.BATTERY_PROPERTY_CAPACITY)
            val heat=if(Build.VERSION.SDK_INT>=29)getSystemService(PowerManager::class.java).currentThermalStatus.coerceIn(0,6) else -1
            val thermal=listOf("Normal","Light","Warm","Hot","Critical","Emergency","Shutdown").getOrElse(heat){"Temperature unavailable"}
            detail.text=getString(R.string.status_detail,getString(if(Capture.front)R.string.front else R.string.rear),battery,thermal)
            video.alpha=if((live&&Capture.choice.mode!=2)||scanning)1f else 0f
            video.keepScreenOn=live||scanning
            ui.postDelayed(this,350)
        }
    }
    private fun TextView.showText(s:String){if(text.toString()!=s)text=s}
    private fun showStartLabel(live:Boolean,paused:Boolean){
        displayedMode=if(live)-1 else Capture.choice.mode
        val verb=if(paused)"Resume" else "Start"
        start.showText(if(live)"Pause" else when(displayedMode){
            1->"$verb with mic";2->"$verb mic";else->if(paused)"Resume video" else "Start video"
        })
    }
    private fun request(op:Int){
        if(op==1 && !Capture.choice.valid(ticket))return
        if(op==1 && Capture.choice.mode!=0 && checkSelfPermission(Manifest.permission.RECORD_AUDIO)!=PackageManager.PERMISSION_GRANTED){
            requestPermissions(arrayOf(Manifest.permission.RECORD_AUDIO),4);return
        }
        if((op==2 || Capture.choice.mode!=2) && checkSelfPermission(Manifest.permission.CAMERA)!=PackageManager.PERMISSION_GRANTED){
            requestPermissions(arrayOf(Manifest.permission.CAMERA),op);return
        }
        if(op==2){scan();return}
        if(Capture.peer==null){Capture.status="Scan the PC QR first";return}
        if(Build.VERSION.SDK_INT>=37 && lan &&
            checkSelfPermission(Manifest.permission.ACCESS_LOCAL_NETWORK)!=PackageManager.PERMISSION_GRANTED){
            requestPermissions(arrayOf(Manifest.permission.ACCESS_LOCAL_NETWORK),5);return
        }
        if(Build.VERSION.SDK_INT>=33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS)!=PackageManager.PERMISSION_GRANTED && !getPreferences(0).getBoolean("asked",false)){
            getPreferences(0).edit().putBoolean("asked",true).apply()
            requestPermissions(arrayOf(Manifest.permission.POST_NOTIFICATIONS),3);return
        }
        try{startForegroundService(Intent(this,Capture::class.java).putExtra("startTicket",ticket))}
        catch(e:Exception){Capture.choice.select(0);Capture.status="Open the app and try again"}
    }
    override fun onRequestPermissionsResult(code:Int,names:Array<out String>,grants:IntArray){
        super.onRequestPermissionsResult(code,names,grants)
        if(code==3 || grants.firstOrNull()==PackageManager.PERMISSION_GRANTED)request(if(code==2)2 else 1)
        else {
            if(code!=2 && Capture.choice.valid(ticket))Capture.choice.select(0)
            Capture.status=when(code){
            5->getString(R.string.network_denied)
            4->"Allow microphone access or choose video only"
            else->"Allow Camera in app permissions"
            }
        }
    }
    private fun manual(){
        if(Capture.peer!=null){Capture.status="Already paired. Select USB or WiFi.";return}
        val pin=EditText(this).apply{hint="PC fingerprint";inputType=InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_CAP_CHARACTERS}
        AlertDialog.Builder(this).setTitle("Verify your PC").setMessage("Enter the 32 characters shown in Manual pairing on the PC.")
            .setView(pin).setNegativeButton("Cancel",null).setPositiveButton("Pair"){_,_->
                try{
                    Capture.peer=Pairing.create(if(lan)"LAN" else "127.0.0.1",pin.text.toString().replace(" ","").uppercase(Locale.ROOT),null)
                    Capture.status="Tap Start and compare the codes"
                }catch(e:Exception){Capture.status="Check the fingerprint"}
            }.openDark()
    }
    override fun onResume(){super.onResume();onScreen=true;Capture.visible=true;orientPreview(video.width,video.height)}
    override fun onPause(){
        onScreen=false;Capture.visible=false
        ui.removeCallbacks(trackingTick);tracker?.close();tracker=null
        ui.removeCallbacks(portraitTick)
        portraitWorker?.close();portraitWorker=null
        Capture.current?.let{if(it.closed || (it.retry && !it.sentVideo))it.finishFromScreen(false)}
        ui.removeCallbacks(restart)
        if(scanner!=null){releaseScanner();Capture.status="Scan cancelled"}
        super.onPause()
    }
    override fun onDestroy(){ui.removeCallbacksAndMessages(null);portraitWorker?.close();releaseScanner();super.onDestroy()}
}
