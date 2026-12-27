#pragma once
#include <emmintrin.h>

// NV12 limited range BT.709 to opaque BGRA, eight pixels at a time.
// Use signed saturating addition for blue before the final channel clamp.
API HRESULT AcPreview(const BYTE* src,int w,int h,BYTE* dst,int stride) {
    if (!src || !dst || stride<w*4 || !((w==1920 && h==1080)||(w==1080 && h==1920)||
        (w==1280 && h==720)||(w==720 && h==1280))) return E_INVALIDARG;
    const __m128i zero=_mm_setzero_si128(), center=_mm_set1_epi16(128);
    for (int y=0;y<h;y++) {
        const BYTE* uv=src+w*(h+y/2);
        BYTE* out=dst+y*stride;
        for (int x=0;x<w;x+=8) {
            auto pairs=_mm_loadl_epi64((const __m128i*)(uv+x));
            auto u=_mm_sub_epi16(_mm_and_si128(pairs,_mm_set1_epi16(255)),center);
            auto v=_mm_sub_epi16(_mm_srli_epi16(pairs,8),center);
            u=_mm_unpacklo_epi16(u,u);v=_mm_unpacklo_epi16(v,v);
            auto l=_mm_unpacklo_epi8(_mm_loadl_epi64((const __m128i*)(src+w*y+x)),zero);
            l=_mm_add_epi16(_mm_mullo_epi16(l,_mm_set1_epi16(74)),_mm_set1_epi16(32-16*74));
            auto channel=[&](__m128i chroma){
                return _mm_packus_epi16(_mm_srai_epi16(_mm_adds_epi16(l,chroma),6),zero);
            };
            auto blue=channel(_mm_mullo_epi16(u,_mm_set1_epi16(135)));
            auto red=channel(_mm_mullo_epi16(v,_mm_set1_epi16(115)));
            auto green=channel(_mm_add_epi16(_mm_mullo_epi16(u,_mm_set1_epi16(-14)),
                                            _mm_mullo_epi16(v,_mm_set1_epi16(-34))));
            auto bg=_mm_unpacklo_epi8(blue,green);
            auto ra=_mm_unpacklo_epi8(red,_mm_set1_epi8(-1));
            _mm_storeu_si128((__m128i*)(out+4*x),_mm_unpacklo_epi16(bg,ra));
            _mm_storeu_si128((__m128i*)(out+4*x+16),_mm_unpackhi_epi16(bg,ra));
        }
    }
    return S_OK;
}
