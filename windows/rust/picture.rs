// NV12 in and out. Work on one chroma pair and its four luma samples
// together. Caller owns the separate frame buffers and cached tables.
#[inline(always)]
fn mix(fg:i32,bg:i32,weight:i32)->i32 { bg+(((fg-bg)*weight+128)>>8) }
#[inline(always)]
fn matte(distance:i32,edge:i32,soft:i32)->i32 {
    ((distance-edge)*256/soft+128).clamp(0,256)
}

// Bilinear reconstruction at the middle of each chroma pair. The luma guide
// downweights neighbors across a real foreground edge in the detail setting.
#[inline(always)]
unsafe fn coverage(m:*const u8, guide:*const u8,x:i32,y:i32,w:i32,h:i32,l:i32,soft:i32)->i32{
    if m.is_null(){return 0}
    let xx=((x+1)*65536/w-128).clamp(0,65279);
    let yy=((y+1)*65536/h-128).clamp(0,65279);
    let i=((yy>>8)*256+(xx>>8)) as usize;
    let a=*m.add(i) as i32;
    let b=*m.add(i+1) as i32;
    let c=*m.add(i+256) as i32;
    let d=*m.add(i+257) as i32;
    if (a|b|c|d)==0{return 0}
    if (a&b&c&d)==255{return 256}
    let u=xx&255;let v=yy&255;
    let mut alpha=mix(mix(d,c,u),mix(b,a,u),v);
    if !guide.is_null() && (1..255).contains(&alpha) {
        let mut sum=0;let mut total=0;
        for (j,wt) in [(i,(256-u)*(256-v)),(i+1,u*(256-v)),(i+256,(256-u)*v),(i+257,u*v)] {
            let weight=wt*(64-(l-*guide.add(j) as i32).abs()).max(6);
            sum+=weight*(*m.add(j) as i32);total+=weight;
        }
        if total>0 {alpha=sum/total;}
    }
    matte(alpha,128,soft.max(104))
}

#[no_mangle]
pub unsafe extern "C" fn ac_picture(src:*const u8,dst:*mut u8,w:i32,h:i32,
    params:*const i32, tone:*const u8, mask:*const u8, backdrop:*const u8, photo:*const u8,
    offset:i32, cos:i32,sin:i32,guide:*const u8) {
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
            for x2 in 0..w/2 {
                let x=x2*2;
                let i=(y*w+x) as usize;
                let uv=(w*h+y2*w+x) as usize;
                let a=coverage(mask,guide,x,y,w,h,*src.add(i) as i32,softness);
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
        let sy=((oy+y*100/zoom)&!1).min(h-2);
        let row=sy*w;
        let dstrow=y*w;
        for x2 in 0..w/2 {
            let x=x2*2;
            let sx=if transform {
                let mut xx=x+offset;
                if xx>=w {xx-=w}
                if p(14)!=0 {xx=w-2-xx}
                ((ox+xx*100/zoom)&!1).min(w-2)
            }else{x};
            let i=row+sx;
            let j=dstrow+x;
            let uv=w*h+row/2+sx;
            let chroma=w*h+dstrow/2+x;
            let input=|pos:i32| *src.add(pos as usize) as i32;
            let mut u=input(uv)-128;
            let mut v=input(uv+1)-128;
            let alpha=coverage(mask,guide,sx,sy,w,h,input(i),softness);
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
    if w<256 || h<256 || w%4!=0 || h%4!=0 || r<6 {
        blur_plane(src,tmp,dst,w,h,r);return
    }
    // Filter a half size NV12 image. Three reduced buffers fit in one full
    // scratch allocation. Average each 2 by 2 block before decimating.
    let stride=w/2;let area=w*h/4;
    let scratch=tmp.add((area*3/2) as usize);
    let result=tmp.add((area*3) as usize);
    for plane in 0..2 {
        let step=plane+1;
        for y in 0..h/2/step {
            let from=src.add((plane*w*h+2*y*w) as usize);
            let to=tmp.add((plane*area+y*stride) as usize);
            for x in 0..stride{
                let sample=from.add((x*2-(x%step)) as usize);
                let next=sample.add(w as usize);
                *to.add(x as usize)=((*sample as u16+*next as u16+*sample.add(step as usize) as u16+*next.add(step as usize) as u16+2)/4) as u8;
            }
        }
    }
    blur_plane(tmp,scratch,result,stride,h/2,r/2);
    for plane in 0..2 {
        let step=plane+1;
        for y in 0..h/2/step {
            let from=result.add((plane*area+y*stride) as usize);
            let to=dst.add((plane*w*h+2*y*w) as usize);
            for x in 0..stride {
                let a=*from.add(x as usize);
                let b=*from.add(if x+step<stride {(x+step) as usize}else{x as usize});
                let sample=to.add((x*2-(x%step)) as usize);
                *sample=a;*sample.add(step as usize)=((a as u16+b as u16+1)/2) as u8;
            }
            core::ptr::copy_nonoverlapping(to,to.add(w as usize),w as usize);
        }
    }
}

unsafe fn blur_plane(src:*const u8,tmp:*mut u8,dst:*mut u8,w:i32,h:i32,r:i32){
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

// Apply optional skin smoothing and eye correction in the face rectangle only.
// Positions are already projected into output pixels. No full frame copy.
#[no_mangle]
pub unsafe extern "C" fn ac_face(buf:*mut u8,w:i32,h:i32,coords:*const i32,beauty:i32,gaze:i32,style:i32){
    if w<16 || h<16 || w>1920 || h>1920 || w%2!=0 || h%2!=0{return}
    let p=|i:usize| *coords.add(i);
    let cx=(p(0)+p(2))/2;let cy=(p(1)+p(3))/2;
    let rx=(p(2)-p(0)).abs()/2;let ry=(p(3)-p(1)).abs()/2;
    if rx<18 || ry<20 || rx>w || ry>h{return}
    if beauty>0 || style!=0 {
        let (lift,warm)=match style{1=>(6,1),2=>(9,5),3=>(5,-4),_=>(0,0)};
        let strength=beauty.clamp(0,100);
        for y in ((cy-ry).max(2)&!1..(cy+ry).min(h-2)).step_by(2){
            let dy=(y-cy)*128/ry;
            for x in ((cx-rx).max(2)&!1..(cx+rx).min(w-2)).step_by(2){
                let dx=(x-cx)*128/rx;
                let feather=((16384-dx*dx-dy*dy)/32).clamp(0,256);
                if feather==0{continue}
                let uv=buf.add((w*h+y/2*w+x) as usize);
                let u=*uv as i32; let v=*uv.add(1) as i32;
                if !(62..=150).contains(&u) || !(111..=199).contains(&v){continue}
                *uv=(u-warm*feather/256) as u8;*uv.add(1)=(v+warm*feather/256) as u8;
                for k in [0,1,w,w+1]{
                    let pix=buf.add((y*w+x+k) as usize);
                    let val=*pix as i32;
                    let mut z=val;
                    if strength>0 {
                        let avg=(*pix.sub(2) as i32+*pix.add(2) as i32+*pix.sub((2*w) as usize) as i32+*pix.add(w as usize) as i32+2)/4;
                        let edge=(22-(avg-val).abs()).max(0);
                        z+=(avg-val)*strength*edge/3000;
                    }
                    z+=lift*(235-val).max(0)/200;
                    *pix=mix(z,val,feather).clamp(0,255) as u8;
                }
            }
        }
    }
    if gaze<=0{return}
    for eye in 0..2{
        let x=p(8+eye*2);let y=p(9+eye*2);
        let ew=p(12+eye);let eh=p(14+eye);
        let dx=x-p(4+eye*2);let dy=y-p(5+eye*2);
        if ew<12 || ew>360 || eh<4 || eh*7<ew || eh>ew || dx.abs()*4>ew || dy.abs()*2>eh{continue}
        let rw=ew/2;let rh=eh/2;
        if x-rw<1 || x+rw>=w-1 || y-rh<1 || y+rh>=h-1{continue}
        // Iterate against the warp so every sample still belongs to the input.
        for j in -rh..=rh{
            let yy=if dy>0{-j}else{j};
            for i in -rw..=rw{
                let xx=if dx>0{-i}else{i};
                let weight=(256-xx*xx*256/(rw*rw)-yy*yy*256/(rh*rh)).max(0)*gaze.min(100)/100;
                let sx=(xx-dx*weight/320).clamp(-rw,rw);
                let sy=(yy-dy*weight/400).clamp(-rh,rh);
                let dest=buf.add(((y+yy)*w+x+xx) as usize);
                let sample=*buf.add(((y+sy)*w+x+sx) as usize) as i32;
                *dest=mix(sample,*dest as i32,weight.min(210)) as u8;
            }
        }
    }
}
