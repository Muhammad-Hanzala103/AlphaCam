// NV12 in and out. Work on one chroma pair and its four luma samples
// together. Caller owns the separate frame buffers and cached tables.
#[inline(always)]
fn mix(fg:i32,bg:i32,weight:i32)->i32 { bg+(((fg-bg)*weight+128)>>8) }
#[inline(always)]
fn matte(distance:i32,edge:i32,soft:i32)->i32 {
    ((distance-edge)*256/soft+128).clamp(0,256)
}

#[no_mangle]
pub unsafe extern "C" fn ac_picture(src:*const u8,dst:*mut u8,w:i32,h:i32,
    params:*const i32, tone:*const u8, mask:*const u8, backdrop:*const u8, photo:*const u8,
    offset:i32, cos:i32,sin:i32) {
    if w<2 || h<2 || w%2!=0 || h%2!=0 || w>1920 || h>1920 {return}
    let p=|i:usize| *params.add(i);
    let mode=p(0);
    let zoom=p(13);
    let width=w*100/zoom;
    let height=h*100/zoom;
    let ox=(w-width)*(100+p(42))/200;
    let oy=(h-height)*(100+p(43))/200;
    let mut border_x=0;
    let mut border_y=0;
    let aspect=match p(45) {1=>100,2=>235,3=>133,_=>0};
    if aspect!=0{
        border_x=((w-h*aspect/100)/2).max(0);
        border_y=((h-w*100/aspect)/2).max(0);
    }
    let (by,bu,bv)=match if mode==2 {4}else{p(4)} {
        1=>(235,128,128),2=>(80,180,100),3=>(76,111,95),
        4=>(173,42,26),5=>(16,128,128),_=>(36,133,124)
    };
    let overlay=p(17)*256/100;
    let edge=p(5)*2;
    let softness=p(6)*2;
    let angle=sin!=0 || cos!=256;
    let transform=zoom!=100 || offset!=0 || p(14)!=0;
    // Exposure, gamma and tone curves never need to touch geometry or chroma.
    if mode==0 && !transform && !angle && p(2)==0 && p(11)==0 && p(12)==0 &&
        p(45)==0 && photo.is_null() {
        let n=(w*h) as usize;
        for i in 0..n {
            *dst.add(i)=*tone.add(*src.add(i) as usize);
        }
        core::ptr::copy_nonoverlapping(src.add(n),dst.add(n),n/2);
        return;
    }
    // A common call uses a matte alone. Avoid all tone, geometry, key and
    // sharpening work. Adjacent luma pixels use the same low resolution mask.
    if (1..=5).contains(&mode) && !transform && !angle && p(2)==0 &&
        p(8)==0 && p(9)==100 && p(11)==0 && p(12)==0 && p(19)==0 &&
        p(45)==0 && p(47)==100 && photo.is_null() {
        for y2 in 0..h/2 {
            let y=y2*2;
            let my=(y*256/h)*256;
            for x2 in 0..w/2 {
                let x=x2*2;
                let i=(y*w+x) as usize;
                let uv=(w*h+y2*w+x) as usize;
                let a=if mask.is_null(){0}else{
                    matte(*mask.add((my+x*256/w) as usize) as i32,128,softness.max(64))
                };
                if a==256 || (a==0 && !backdrop.is_null()) {
                    let data=if a==256{src}else{backdrop};
                    for pos in [i,i+w as usize,uv] {
                        core::ptr::copy_nonoverlapping(data.add(pos),dst.add(pos),2);
                    }
                }else{
                    let apply=|j:usize,bg:i32|{
                        let b=if backdrop.is_null(){bg}else{*backdrop.add(j) as i32};
                        *dst.add(j)=mix(*src.add(j) as i32,b,a) as u8;
                    };
                    apply(i,by);apply(i+1,by);apply(i+w as usize,by);apply(i+w as usize+1,by);
                    apply(uv,bu);apply(uv+1,bv);
                }
            }
        }
        return;
    }
    for y2 in 0..h/2 {
        let y=y2*2;
        let sy=(oy+y*100/zoom)&!1;
        let row=sy*w;
        let dstrow=y*w;
        let my=(sy*256/h)*256;
        for x2 in 0..w/2 {
            let x=x2*2;
            let sx=if transform {
                let mut xx=x+offset;
                if xx>=w {xx-=w}
                if p(14)!=0 {xx=w-2-xx}
                (ox+xx*100/zoom)&!1
            }else{x};
            let i=row+sx;
            let j=dstrow+x;
            let uv=w*h+row/2+sx;
            let chroma=w*h+dstrow/2+x;
            let input=|pos:i32| *src.add(pos as usize) as i32;
            let mut u=input(uv)-128;
            let mut v=input(uv+1)-128;
            let alpha=if !mask.is_null(){
                let m=*mask.add((my+sx*256/w) as usize) as i32;
                matte(m,128,softness.max(64))
            }else{0};
            let mut a=match mode{
                1..=5=>alpha,
                6|7=>{
                    let diff=match p(44){
                        1=>v*2,2=> -u*2,3=> -v*2,4=>u+v,
                        _ if mode==6=> -u-v,_=>u*2
                    };
                    256-matte(diff,edge,softness)
                },
                8=>matte(input(i),p(5)*255/100,softness),
                _=>256
            };
            if !photo.is_null() && p(46)!=0 {
                let m=*photo.add(j as usize) as i32;
                a=a*(if p(46)==1 {m}else{255-m})/255;
            }
            let light=if p(2)==0{0}else{
                let skin=if v>0 && u<6 {100}else{50};
                p(2)*skin*alpha/40000
            };
            if angle {
                let pair=((u*cos-v*sin)>>8,(u*sin+v*cos)>>8);
                u=pair.0;v=pair.1;
            }
            u=128+u-p(11);v=128+v+p(11);
            let compose=|idx:i32,f:i32,solid:i32|{
                let back=if backdrop.is_null(){solid}else{*backdrop.add(idx as usize) as i32};
                let mut z=mix(f,back,a);
                if !photo.is_null() && overlay>0 {z=mix(*photo.add(idx as usize) as i32,z,overlay)}
                z.clamp(0,255) as u8
            };
            let bars=x<border_x || x>=w-border_x || y<border_y || y>=h-border_y;
            *dst.add(chroma as usize)=if bars{128}else{compose(chroma,u,bu)};
            *dst.add(chroma as usize+1)=if bars{128}else{compose(chroma+1,v,bv)};
            let write=|delta:i32|{
                let k=i+delta;
                let mut l=input(k);
                if p(12)>0 && sx>0 && sx<w-2 && sy>0 && sy<h-2 {
                    let neighbours=input(k-1)+input(k+1)+input(k-w)+input(k+w);
                    l+=(4*l-neighbours)*p(12)/400;
                }
                l=*tone.add(l.clamp(0,255) as usize) as i32;
                l+=light*(255-l)/255;
                *dst.add((j+delta) as usize)=if bars{16}else{compose(j+delta,l,by)};
            };
            write(0);write(1);write(w);write(w+1);
        }
    }
}

// Box blur with sliding sums and replicated edge samples.
// The same code handles paired chroma without mixing U and V.
#[no_mangle]
pub unsafe extern "C" fn ac_blur(src:*const u8,tmp:*mut u8,dst:*mut u8,w:i32,h:i32,r:i32){
    if !(1..=60).contains(&r) || w<128 || h<128{return}
    for plane in 0..2{
        let step=plane+1;
        let base=plane*w*h;
        let rows=h/step;
        let radius=r/step+1;
        let scale=65536/(2*radius+1);
        for y in 0..rows{
            for c in 0..step{
                let ptr=src.add((base+y*w+c) as usize);
                let out=tmp.add((base+y*w+c) as usize);
                let sample=|x:i32| *ptr.add((x.clamp(0,w/step-1)*step) as usize) as i32;
                let mut sum=0;
                for x in -radius..=radius{sum+=sample(x)}
                for x in 0..w/step {
                    *out.add((x*step) as usize)=((sum*scale+32768)>>16) as u8;
                    sum+=sample(x+radius+1)-sample(x-radius);
                }
            }
        }
        // Small vertical stripes keep both rows and running totals cache friendly.
        let mut sums=[0i32;128];
        let mut x=0;
        while x<w{
            let n=(w-x).min(128);
            let row=|y:i32|tmp.add((base+y.clamp(0,rows-1)*w+x) as usize);
            for j in 0..n{
                let mut sum=0;
                for y in -radius..=radius{sum+=*row(y).add(j as usize) as i32}
                *sums.as_mut_ptr().add(j as usize)=sum;
            }
            for y in 0..rows{
                let out=dst.add((base+y*w+x) as usize);
                let add=row(y+radius+1);let sub=row(y-radius);
                for j in 0..n as usize{
                    let sum=&mut *sums.as_mut_ptr().add(j);
                    *out.add(j)=((*sum*scale+32768)>>16) as u8;
                    *sum+=*add.add(j) as i32 - *sub.add(j) as i32;
                }
            }
            x+=n;
        }
    }
}
