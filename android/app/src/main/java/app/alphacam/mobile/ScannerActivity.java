package app.alphacam.mobile;

import android.app.*;
import android.os.*;
import android.content.*;
import android.content.pm.PackageManager;
import android.graphics.*;
import android.graphics.drawable.GradientDrawable;
import android.hardware.Camera;
import android.text.InputType;
import android.view.*;
import android.widget.*;
import android.Manifest;
import com.google.zxing.*;
import com.google.zxing.common.HybridBinarizer;
import com.google.zxing.qrcode.QRCodeReader;
import java.util.*;

public abstract class ScannerActivity extends Activity {
    Camera scanner;
    void releaseScanner(){
        if(scanner!=null){
            try{scanner.setPreviewCallback(null);scanner.stopPreview();}catch(Exception ignored){}
            scanner.release();scanner=null;
        }
    }
    void scan(){
        if(Capture.texture==null){Capture.status="Wait for preview and try again";return;}
        try{
            int rear=0;
            Camera.CameraInfo info=new Camera.CameraInfo();
            for(int idx=0;idx<Camera.getNumberOfCameras();idx++){
                Camera.getCameraInfo(idx,info);
                if(info.facing==Camera.CameraInfo.CAMERA_FACING_BACK){rear=idx;break;}
            }
            scanner=Camera.open(rear);
            scanner.setDisplayOrientation((info.orientation-(Capture.portrait?0:90)+360)%360);
            Camera.Parameters cfg=scanner.getParameters();
            Camera.Size sz=cfg.getSupportedPreviewSizes().stream().filter(s->s.width<=1280 && s.width*9==s.height*16)
                .max(Comparator.comparingInt(s->s.width)).orElse(cfg.getPreviewSize());
            cfg.setPreviewSize(sz.width,sz.height);
            if(cfg.getSupportedFocusModes().contains("continuous-picture"))cfg.setFocusMode("continuous-picture");
            scanner.setParameters(cfg);scanner.setPreviewTexture(Capture.texture);
            scanner.setPreviewCallback(new Camera.PreviewCallback(){
                long last;
                public void onPreviewFrame(byte[] data,Camera cam){
                    long now=SystemClock.elapsedRealtime();
                    if(cam!=scanner || now-last<200)return;last=now;
                    try{
                        var src=new PlanarYUVLuminanceSource(data,sz.width,sz.height,0,0,sz.width,sz.height,false);
                        var code=new QRCodeReader().decode(new BinaryBitmap(new HybridBinarizer(src)));
                        Pairing p=Pairing.qr(code.getText());
                        if(Capture.peer!=null && Capture.peer.pin.equals(p.pin))p.secret=Capture.peer.secret;
                        releaseScanner();Capture.peer=p;Capture.status="PC selected   •   Tap Start to approve";
                    }catch(ReaderException ignored){}catch(Exception e){Capture.status="Use an AlphaCam QR only";}
                }
            });
            scanner.startPreview();Capture.status="Point the rear camera at the PC QR";
        }catch(Exception e){releaseScanner();Capture.status="Scanner busy. Try Connection.";}
    }

}