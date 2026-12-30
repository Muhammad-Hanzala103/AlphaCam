package app.alphacam.mobile

internal object StreamPolicy {
    init { System.loadLibrary("alpha") }
    @JvmStatic external fun share(height:Int,fps:Int,motion:Int,limit:Int,saver:Int,busy:Int,previous:Int):Int
    @JvmStatic external fun light(level:Int,highlights:Int,bias:Int):Int
    @JvmStatic external fun target(height: Int, usb: Int, thermal: Int, congested: Int, requested: Int, fps: Int): Int
    @JvmStatic external fun portraitInterval(cost: Long, thermal: Int): Long
    @JvmStatic external fun tenths(frames: Int, millis: Long): Int
    @JvmStatic external fun state(live: Int, paused: Int, scan: Int, paired: Int): Int
}
