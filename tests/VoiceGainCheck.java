package app.alphacam.mobile;

import java.util.Arrays;

public final class VoiceGainCheck {
    static void require(boolean valid, String description) {
        if (!valid) throw new AssertionError(description);
        System.out.println("PASS " + description);
    }
    public static void main(String[] args) {
        VoiceGain gain = new VoiceGain();
        float[] block = new float[960];
        for (int i=0; i<10; i++) gain.process(block,true);
        require(gain.peakDb==-96 && block[0]==0, "Silence stays silent");
        for (int i=0; i<150; i++) {
            Arrays.fill(block,0.001f);
            gain.process(block,true);
        }
        require(gain.peakDb==-36 && block[959]<0.01585f, "Quiet input receives at most 24 dB of boost");
        block[0]=-1f;
        block[959]=1f;
        gain.process(block,true);
        require(Math.abs(block[0])<=.651f && Math.abs(block[959])<=.651f, "Full scale transients retain headroom");
        Arrays.fill(block,-0.5f);
        gain.process(block,false);
        require(block[0]==-.5f && block[959]==-.5f, "Disabled boost leaves samples unchanged");
        block[42]=Float.NaN;
        gain.process(block,true);
        require(block[42]==0f,"Malformed sample cannot poison future levels");
    }
}
