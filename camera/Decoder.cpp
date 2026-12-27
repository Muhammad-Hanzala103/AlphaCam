// AlphaCam. Synchronous Microsoft H.264 MFT, one access unit per input sample.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <d3d11_4.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mferror.h>
#include <mftransform.h>
#include <wmcodecdsp.h>
#include <wrl/client.h>
#include <new>
#include <stdio.h>
#include <algorithm>
static const GUID kLowLatency={0x9c27891a,0xed7a,0x40e1,{0x88,0xe8,0xb2,0x27,0x27,0xa0,0x24,0xee}};
using Microsoft::WRL::ComPtr;
#define CHECK(expr) do { HRESULT r_=(expr); if (FAILED(r_)) return r_; } while(0)
#define API extern "C" __declspec(dllexport)

#include "Orientation.h"
#include "Preview.h"

struct Decoder {
    LONGLONG duration=0;
    ComPtr<ID3D11Device> dev;
    ComPtr<ID3D11DeviceContext> ctx;
    ComPtr<IMFDXGIDeviceManager> manager;
    ComPtr<ID3D11Texture2D> staging;
    ComPtr<IMFTransform> mft;
    HRESULT hardware(){
        UINT token=0;
        CHECK(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,
             D3D11_CREATE_DEVICE_VIDEO_SUPPORT|D3D11_CREATE_DEVICE_BGRA_SUPPORT,
             nullptr,0,D3D11_SDK_VERSION,&dev,nullptr,&ctx));
        ComPtr<ID3D11Multithread> threads;
        CHECK(dev.As(&threads));
        threads->SetMultithreadProtected(TRUE);
        CHECK(MFCreateDXGIDeviceManager(&token,&manager));
        CHECK(manager->ResetDevice(dev.Get(),token));
        return mft->ProcessMessage(MFT_MESSAGE_SET_D3D_MANAGER,reinterpret_cast<ULONG_PTR>(manager.Get()));
    }
    HRESULT readGpu(IMFMediaBuffer* b,BYTE* dst){
        ComPtr<IMFDXGIBuffer> gpu;
        CHECK(b->QueryInterface(IID_PPV_ARGS(&gpu)));
        ComPtr<ID3D11Texture2D> source;
        CHECK(gpu->GetResource(IID_PPV_ARGS(&source)));
        UINT sub=0;
        CHECK(gpu->GetSubresourceIndex(&sub));
        D3D11_TEXTURE2D_DESC d{};
        source->GetDesc(&d);
        if(d.Format!=DXGI_FORMAT_NV12 || d.Width<w || d.Height<h) return E_INVALIDARG;
        if(!staging){
            d.MipLevels=1; d.ArraySize=1; d.Usage=D3D11_USAGE_STAGING;
            d.BindFlags=0; d.MiscFlags=0; d.CPUAccessFlags=D3D11_CPU_ACCESS_READ;
            CHECK(dev->CreateTexture2D(&d,nullptr,&staging));
        }
        ctx->CopySubresourceRegion(staging.Get(),0,0,0,0,source.Get(),sub,nullptr);
        D3D11_MAPPED_SUBRESOURCE data{};
        CHECK(ctx->Map(staging.Get(),0,D3D11_MAP_READ,0,&data));
        const BYTE* p=(const BYTE*)data.pData;
        if(data.RowPitch==w && d.Height==h) memcpy(dst,p,w*h*3/2);
        else {
            for(UINT y=0;y<h;y++)memcpy(dst+y*w,p+y*data.RowPitch,w);
            for(UINT y=0;y<h/2;y++)memcpy(dst+(y+h)*w,p+(d.Height+y)*data.RowPitch,w);
        }
        ctx->Unmap(staging.Get(),0);
        return S_OK;
    }
    ComPtr<IMFSample> reuse;
    UINT32 w,h,stride,rows;
    HRESULT output() {
        reuse.Reset();staging.Reset();
        for(DWORD i=0;;++i){
            ComPtr<IMFMediaType> t;
            CHECK(mft->GetOutputAvailableType(0,i,&t));
            GUID g{};
            if(FAILED(t->GetGUID(MF_MT_SUBTYPE,&g)) || g!=MFVideoFormat_NV12) continue;
            UINT64 size=0;
            CHECK(t->GetUINT64(MF_MT_FRAME_SIZE,&size));
            rows=UINT32(size);
            if ((size>>32)!=w || rows<h || rows>h+32 || (rows&1)) return MF_E_INVALIDMEDIATYPE;
            if(FAILED(t->GetUINT32(MF_MT_DEFAULT_STRIDE,&stride))) stride=w;
            if(stride<w || stride>w+512) return MF_E_INVALIDMEDIATYPE;
            CHECK(mft->SetOutputType(0,t.Get(),0));
            MFT_OUTPUT_STREAM_INFO info{};
            CHECK(mft->GetOutputStreamInfo(0,&info));
            if(!(info.dwFlags&(MFT_OUTPUT_STREAM_PROVIDES_SAMPLES|MFT_OUTPUT_STREAM_CAN_PROVIDE_SAMPLES))){
                ComPtr<IMFMediaBuffer> b;
                CHECK(MFCreateSample(&reuse));
                CHECK(MFCreateMemoryBuffer(std::max<DWORD>(info.cbSize,stride*rows*3/2),&b));
                CHECK(reuse->AddBuffer(b.Get()));
            }
            return S_OK;
        }
    }
    HRESULT init(UINT32 width,UINT32 height,bool gpu,UINT32 fps){
        duration=10000000LL/fps;
        w=width; h=height;
        CHECK(CoCreateInstance(CLSID_CMSH264DecoderMFT,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&mft)));
        ComPtr<IMFAttributes> attrs;
        if(SUCCEEDED(mft->GetAttributes(&attrs))) attrs->SetUINT32(kLowLatency,1);
        if(gpu){CHECK(hardware());}
        ComPtr<IMFMediaType> t;
        CHECK(MFCreateMediaType(&t));
        CHECK(t->SetGUID(MF_MT_MAJOR_TYPE,MFMediaType_Video));
        CHECK(t->SetGUID(MF_MT_SUBTYPE,MFVideoFormat_H264));
        CHECK(t->SetUINT32(MF_MT_INTERLACE_MODE,MFVideoInterlace_Progressive));
        CHECK(t->SetUINT64(MF_MT_FRAME_SIZE,(UINT64(w)<<32)|h));
        CHECK(t->SetUINT64(MF_MT_FRAME_RATE,(UINT64(fps)<<32)|1));
        CHECK(mft->SetInputType(0,t.Get(),0));
        CHECK(output());
        CHECK(mft->ProcessMessage(MFT_MESSAGE_NOTIFY_BEGIN_STREAMING,0));
        return mft->ProcessMessage(MFT_MESSAGE_NOTIFY_START_OF_STREAM,0);
    }
    HRESULT drain(BYTE* dst,LONGLONG* pts){
        for(int i=0;i<5;++i){
            MFT_OUTPUT_DATA_BUFFER out{};
            if(reuse){ComPtr<IMFMediaBuffer> bb; CHECK(reuse->GetBufferByIndex(0,&bb)); CHECK(bb->SetCurrentLength(0));} out.pSample=reuse.Get();
            DWORD state=0;
            HRESULT hr=mft->ProcessOutput(0,1,&out,&state);
            if(out.pEvents) out.pEvents->Release();
            ComPtr<IMFSample> allocated;
            if(out.pSample && out.pSample!=reuse.Get()) allocated.Attach(out.pSample);
            if(hr==MF_E_TRANSFORM_NEED_MORE_INPUT) return S_FALSE;
            if(hr==MF_E_TRANSFORM_STREAM_CHANGE){ CHECK(output()); continue; }
            CHECK(hr);
            if(!out.pSample) return E_UNEXPECTED;
            ComPtr<IMFMediaBuffer> b;
            CHECK(out.pSample->GetBufferByIndex(0,&b));
            LONGLONG ts;
            CHECK(out.pSample->GetSampleTime(&ts));
            *pts=ts/10;
            if(manager)return readGpu(b.Get(),dst);
            BYTE* src=nullptr;
            DWORD len=0;
            CHECK(b->Lock(&src,nullptr,&len));
            if(len<stride*rows*3/2){ b->Unlock(); return E_INVALIDARG; }
            if(stride==w && rows==h) memcpy(dst,src,w*h*3/2);
            else {
                for(UINT y=0;y<h;y++) memcpy(dst+y*w,src+y*stride,w);
                for(UINT y=0;y<h/2;y++) memcpy(dst+(h+y)*w,src+(rows+y)*stride,w);
            }
            b->Unlock();
            return S_OK;
        }
        return E_FAIL;
    }
};
API HRESULT AcOpen(UINT32 w,UINT32 h,Decoder** ptr,int preferGpu,UINT32 fps){
    if (fps!=30 && fps!=60) return E_INVALIDARG;
    if(!((w==1280&&h==720)||(w==1920&&h==1080))) return E_INVALIDARG;
    CHECK(MFStartup(MF_VERSION,MFSTARTUP_LITE));
    Decoder* d=new(std::nothrow) Decoder();
    HRESULT hr=d?d->init(w,h,preferGpu!=0,fps):E_OUTOFMEMORY;
    if(FAILED(hr) && preferGpu){delete d;d=new(std::nothrow) Decoder();hr=d?d->init(w,h,false,fps):E_OUTOFMEMORY;}
    if(FAILED(hr)){ delete d; MFShutdown(); return hr; }
    *ptr=d; return d->manager ? S_OK : S_FALSE;
}
API HRESULT AcDecode(Decoder* d,BYTE* src,DWORD n,LONGLONG pts,BYTE* dst,LONGLONG* actual){
    if(!d || !n || n>4194304) return E_INVALIDARG;
    ComPtr<IMFSample> s;
    ComPtr<IMFMediaBuffer> b;
    CHECK(MFCreateSample(&s));
    CHECK(MFCreateMemoryBuffer(n,&b));
    BYTE* p=nullptr;
    CHECK(b->Lock(&p,nullptr,nullptr));
    memcpy(p,src,n);
    b->Unlock();
    CHECK(b->SetCurrentLength(n));
    CHECK(s->AddBuffer(b.Get()));
    CHECK(s->SetSampleTime(pts*10));
    CHECK(s->SetSampleDuration(d->duration));
    HRESULT hr=d->mft->ProcessInput(0,s.Get(),0);
    if(hr==MF_E_NOTACCEPTING){
        HRESULT got=d->drain(dst,actual);
        CHECK(got);
        CHECK(d->mft->ProcessInput(0,s.Get(),0));
        return got;
    }
    CHECK(hr);
    return d->drain(dst,actual);
}
API void AcClose(Decoder* d){ if(d){ delete d; MFShutdown(); } }





