package app.alphacam.mobile

import android.content.Context

/** Keep each resolution's last manual target when switching transport or size. */
internal object Quality {
    private fun key(usb:Boolean)=if(usb) "usb" else "wifi"
    private fun prefs(ctx:Context)=ctx.getSharedPreferences("video", Context.MODE_PRIVATE)

    @JvmStatic fun height(ctx:Context, usb:Boolean):Int =
        if(prefs(ctx).getInt(key(usb),1080)==1080)1080 else 720
    @JvmStatic fun fps(ctx:Context,usb:Boolean):Int =
        if(prefs(ctx).getInt(key(usb)+"Fps",30)==60)60 else 30

    @JvmStatic fun rate(ctx:Context,usb:Boolean,height:Int):Int =
        prefs(ctx).getInt(key(usb)+height,0).takeIf{it in 2..40}?:0

    @JvmStatic fun valid(height:Int,mbps:Int,fps:Int) =
        (fps==30 || fps==60) &&
        (height==720 || height==1080) && (mbps==0 || mbps in 2..40)

    @JvmStatic fun save(ctx:Context,usb:Boolean,height:Int,mbps:Int,fps:Int) {
        require(valid(height,mbps,fps))
        prefs(ctx).edit().putInt(key(usb)+"Fps",fps).putInt(key(usb),height).putInt(key(usb)+height,mbps).apply()
    }
}
