#include <jni.h>
#include <opus.h>
#if defined(__arm__)
// ARM EABI reference in the compiler builtins for integer division.
__attribute__((visibility("hidden"))) int rust_eh_personality(void){return 8;}
#endif
#define JNI_METHOD(name) Java_app_alphacam_mobile_Voice_##name

JNIEXPORT jlong JNICALL JNI_METHOD(open)(JNIEnv *env, jclass cls) {
    int error;
    OpusEncoder *enc=opus_encoder_create(48000,1,OPUS_APPLICATION_AUDIO,&error);
    if (!enc) return 0;
    // The numeric control clamps mono at 300k. Use the exact 800 byte budget per 20 ms.
    if (opus_encoder_ctl(enc,OPUS_SET_BITRATE(OPUS_BITRATE_MAX)) ||
        opus_encoder_ctl(enc,OPUS_SET_VBR(0)) ||
        opus_encoder_ctl(enc,OPUS_SET_LSB_DEPTH(24)) ||
        opus_encoder_ctl(enc,OPUS_SET_COMPLEXITY(6))) {
        opus_encoder_destroy(enc); return 0;
    }
    return (jlong)enc;
}
JNIEXPORT jint JNICALL JNI_METHOD(encode)(JNIEnv *env,jclass cls,jlong ptr,jfloatArray samples,jbyteArray packet) {
    float pcm[960]; unsigned char out[800];
    if(!ptr || (*env)->GetArrayLength(env,samples)!=960 || (*env)->GetArrayLength(env,packet)!=800)return -1;
    (*env)->GetFloatArrayRegion(env,samples,0,960,pcm);
    int n=opus_encode_float((OpusEncoder*)ptr,pcm,960,out,800);
    if(n>0 && n<800 && opus_packet_pad(out,n,800)==OPUS_OK)n=800;
    if(n>0)(*env)->SetByteArrayRegion(env,packet,0,n,(jbyte*)out);
    return n;
}
JNIEXPORT void JNICALL JNI_METHOD(close)(JNIEnv* env,jclass cls,jlong ptr){
    if(ptr)opus_encoder_destroy((OpusEncoder*)ptr);
}
