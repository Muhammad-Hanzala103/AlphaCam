package app.alphacam.mobile;

/** One mono 20 ms block at a time. Boost is applied before the Opus encoder. */
final class VoiceGain {
    private float gain = 1f;
    private float peak;
    private int ticks;
    volatile int peakDb = -96;

    void process(float[] pcm, boolean boost) {
        float max = 0;
        for (int i=0;i<pcm.length;i++) {
            if (!Float.isFinite(pcm[i])) pcm[i]=0;
            max=Math.max(max,Math.abs(pcm[i]));
        }
        // Bounded gain with fast attenuation and gradual recovery between phrases.
        float target = boost ? Math.min(15.84893f, .65f/Math.max(max,.0001f)) : 1f;
        float next = !boost || target<gain ? target : gain+.045f*(target-gain);
        float start = boost ? Math.min(gain,next) : 1f;
        for(int i=0;i<pcm.length;i++){
            float v=pcm[i]*(start+(next-start)*(i+1)/pcm.length);
            pcm[i]=Math.max(-1f,Math.min(1f,v));
            peak=Math.max(peak,Math.abs(pcm[i]));
        }
        gain=next;
        if(++ticks==10){
            peakDb=Math.max(-96,Math.round((float)(20*Math.log10(Math.max(peak,.00001f)))));
            peak=0;ticks=0;
        }
    }
}
