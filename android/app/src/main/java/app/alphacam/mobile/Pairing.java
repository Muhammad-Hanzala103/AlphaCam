package app.alphacam.mobile;

import android.content.Context;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;
import java.io.*;
import java.net.*;
import java.security.*;
import java.security.cert.*;
import java.util.Arrays;
import javax.crypto.*;
import javax.crypto.spec.GCMParameterSpec;
import javax.net.ssl.*;

final class Pairing {
    static final int PORT=37921;
    String ip,pin;
    byte[] secret,invite;
    int mode;
    static String hex(byte[] bytes){
        StringBuilder s=new StringBuilder();
        for(byte b:bytes)s.append(String.format(java.util.Locale.ROOT,"%02X",b&255));
        return s.toString();
    }
    static byte[] decode(String s){
        if(!s.matches("[0-9A-F]{64}"))throw new IllegalArgumentException("Invalid QR");
        byte[] b=new byte[32];
        for(int i=0;i<32;i++)b[i]=(byte)Integer.parseInt(s.substring(2*i,2*i+2),16);
        return b;
    }
    static InetAddress address(String s)throws Exception{
        if(!s.matches("[0-9]{1,3}(\\.[0-9]{1,3}){3}"))throw new IOException("Use the PC address");
        InetAddress a=InetAddress.getByName(s);
        if(!a.isSiteLocalAddress() && !a.isLinkLocalAddress() && !s.equals("127.0.0.1"))
            throw new IOException("Use a private address");
        return a;
    }
    static Pairing create(String ip,String pin,String invitation)throws Exception{
        if(!ip.equals("LAN"))address(ip);
        if(!pin.matches("[A-F0-9]{32}([A-F0-9]{32})?"))throw new IOException("Check the fingerprint");
        Pairing p=new Pairing();
        p.ip=ip;p.pin=pin;p.secret=new byte[32];new SecureRandom().nextBytes(p.secret);
        p.invite=invitation==null?new byte[32]:decode(invitation);
        p.mode=invitation==null?2:1;
        return p;
    }
    static Pairing qr(String payload)throws Exception{
        String[] parts=payload.split("\\|");
        if(parts.length!=5 || !parts[0].equals("AC1") || !parts[2].equals(""+PORT) || parts[3].length()!=64)
            throw new IOException("Scan the AlphaCam QR");
        return create(parts[1],parts[3],parts[4]);
    }
    String check()throws Exception{return hex(MessageDigest.getInstance("SHA-256").digest(secret)).substring(0,8);}
    static Key storage()throws Exception{
        String alias="app.alphacam.peer";
        KeyStore ks=KeyStore.getInstance("AndroidKeyStore");
        ks.load(null);
        if(ks.containsAlias(alias))return ks.getKey(alias,null);
        KeyGenerator kg=KeyGenerator.getInstance("AES","AndroidKeyStore");
        kg.init(new KeyGenParameterSpec.Builder(alias,KeyProperties.PURPOSE_ENCRYPT|KeyProperties.PURPOSE_DECRYPT)
            .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build());
        return kg.generateKey();
    }
    void save(Context ctx)throws Exception{
        Cipher c=Cipher.getInstance("AES/GCM/NoPadding");
        c.init(Cipher.ENCRYPT_MODE,storage());
        byte[] val=c.doFinal(secret);
        String packed=Base64.encodeToString(c.getIV(),Base64.NO_WRAP)+"."+Base64.encodeToString(val,Base64.NO_WRAP);
        if(!ctx.getSharedPreferences("pair",0).edit().putString("ip",ip).putString("pin",pin).putString("key",packed).commit())
            throw new IOException("Cannot save pairing");
        mode=0;invite=new byte[32];
    }
    static Pairing load(Context ctx){
        try{
            var prefs=ctx.getSharedPreferences("pair",0);
            String[] packed=prefs.getString("key","").split("\\.");
            if(packed.length!=2)return null;
            Pairing p=create(prefs.getString("ip",""),prefs.getString("pin",""),null);
            Cipher c=Cipher.getInstance("AES/GCM/NoPadding");
            c.init(Cipher.DECRYPT_MODE,storage(),new GCMParameterSpec(128,Base64.decode(packed[0],0)));
            p.secret=c.doFinal(Base64.decode(packed[1],0));p.mode=0;return p;
        }catch(Exception e){return null;}
    }
    static String wifi(){
        try{
            String fallback="";
            for(NetworkInterface nic:java.util.Collections.list(NetworkInterface.getNetworkInterfaces())){
                if(!nic.isUp() || nic.isLoopback())continue;
                for(InetAddress addr:java.util.Collections.list(nic.getInetAddresses())){
                    if(addr instanceof Inet4Address && addr.isSiteLocalAddress()){
                        if(nic.getName().startsWith("wlan"))return addr.getHostAddress();
                        if(fallback.isEmpty())fallback=addr.getHostAddress();
                    }
                }
            }
            return fallback;
        }catch(Exception ignored){}
        return "";
    }
    SSLSocket open(Socket connection)throws Exception{
        if(!connection.isConnected())connection.connect(new InetSocketAddress(address(ip),PORT),4500);
        connection.setSoTimeout(8000);
        // Request only the public certificate. Never send identity or media before TLS.
        DataOutputStream request=new DataOutputStream(connection.getOutputStream());
        request.writeBytes("ACP1");request.flush();
        DataInputStream reply=new DataInputStream(connection.getInputStream());
        int length;
        try{length=reply.readInt();}
        catch(EOFException e){throw new SSLHandshakeException("Update Windows AlphaCam to 0.9.1");}
        if(length<128 || length>8192)throw new SSLHandshakeException("Update Windows AlphaCam to 0.9.1");
        byte[] encoded=new byte[length];reply.readFully(encoded);
        String fingerprint=hex(MessageDigest.getInstance("SHA-256").digest(encoded));
        if(!fingerprint.startsWith(pin))throw new SSLHandshakeException("Different PC");
        X509Certificate cert=(X509Certificate)CertificateFactory.getInstance("X.509")
            .generateCertificate(new ByteArrayInputStream(encoded));
        cert.checkValidity();
        cert.verify(cert.getPublicKey());
        if(!Arrays.equals(encoded,cert.getEncoded()))throw new SSLHandshakeException("Invalid certificate");
        KeyStore trusted=KeyStore.getInstance(KeyStore.getDefaultType());
        trusted.load(null,null);
        trusted.setCertificateEntry("AlphaCam",cert);
        TrustManagerFactory factory=TrustManagerFactory.getInstance(TrustManagerFactory.getDefaultAlgorithm());
        factory.init(trusted);
        SSLContext ctx=SSLContext.getInstance("TLS");
        ctx.init(null,factory.getTrustManagers(),null);
        SSLSocket s=(SSLSocket)ctx.getSocketFactory().createSocket(connection,"AlphaCam",PORT,true);
        s.setUseClientMode(true);
        s.setEnabledProtocols(Arrays.asList(s.getSupportedProtocols()).contains("TLSv1.3")?
            new String[]{"TLSv1.3","TLSv1.2"}:new String[]{"TLSv1.2"});
        s.setTcpNoDelay(true);s.setSoTimeout(10000);
        s.startHandshake();
        if(!MessageDigest.isEqual(encoded,s.getSession().getPeerCertificates()[0].getEncoded()))
            throw new SSLHandshakeException("PC certificate changed");
        pin=fingerprint;
        return s;
    }
    long authenticate(SSLSocket s,Context ctx)throws Exception{
        s.setSoTimeout(mode==2?45000:8000);
        DataOutputStream out=new DataOutputStream(s.getOutputStream());
        out.writeBytes("AC07");out.writeByte(mode);out.write(invite);out.write(secret);out.flush();
        DataInputStream in=new DataInputStream(s.getInputStream());
        if(in.read()!=1)throw new SecurityException("Pairing expired or declined. Forget on both devices and pair again.");
        long generation=in.readLong();
        save(ctx);
        s.setSoTimeout(0);
        return generation;
    }
}
