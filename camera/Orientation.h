#pragma once
#include <stdint.h>

// Rotate luma and chroma separately. An interleaved UV sample is one unit.
// The small tiles keep source and destination rows in cache.
template<class T>
static void turnPlane(const T* src,T* dst,int w,int h,int turns) {
    if(turns==2){
        for(int i=0;i<w*h;++i)dst[w*h-1-i]=src[i];
        return;
    }
    constexpr int tile=16;
    for(int y0=0;y0<h;y0+=tile){
        const int endY=(y0+tile<h)?y0+tile:h;
        for(int x0=0;x0<w;x0+=tile){
            const int endX=(x0+tile<w)?x0+tile:w;
            for(int x=x0;x<endX;++x){
                if(turns==1){
                    T* row=dst+x*h;
                    for(int y=y0;y<endY;++y)row[h-1-y]=src[y*w+x];
                }else{
                    T* row=dst+(w-1-x)*h;
                    for(int y=y0;y<endY;++y)row[y]=src[y*w+x];
                }
            }
        }
    }
}

API HRESULT AcRotate(const BYTE* src,BYTE* dst,int w,int h,int turns){
    if(!src||!dst||src==dst||turns<1||turns>3||
       !((w==1280&&h==720)||(w==1920&&h==1080)))return E_INVALIDARG;
    turnPlane(src,dst,w,h,turns);
    turnPlane(reinterpret_cast<const uint16_t*>(src+w*h),
              reinterpret_cast<uint16_t*>(dst+w*h),w/2,h/2,turns);
    return S_OK;
}
