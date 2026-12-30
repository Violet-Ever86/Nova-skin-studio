// Run in a new directory using Node with zlib.crc32. Only .novafx files
// go to the workshop. All frames are computed offline, without dependencies.
const fs = require("node:fs");
const zlib = require("node:zlib");
const frames = 24, columns = 6, tau = Math.PI * 2;
function word(n) {
    const bytes = Buffer.alloc(4);
    bytes.writeUInt32BE(n >>> 0);
    return bytes;
}
function chunk(name, data) {
    const bytes = Buffer.concat([Buffer.from(name), data]);
    return Buffer.concat([word(data.length), bytes, word(zlib.crc32(bytes))]);
}
const g = x => Math.exp(-x*x);
const clamp = x => Math.min(1, Math.max(x,0));
function bake(name, w, h, header, shade) {
    const width = w*columns, height = h*frames/columns, stride = 1+width*4;
    if (width*height > 4194304 || width > 4096 || height > 4096) throw Error('Atlas too large');
    const pixels = Buffer.alloc(height*stride);
    for (let n=0; n<frames; ++n) {
        const phase = tau*n/frames;
        const offset = Math.floor(n/columns)*h*stride+(n%columns)*w*4+1;
        for (let y=0; y<h; ++y) for (let x=0; x<w; ++x) {
            const [r,green,blue,a] = shade((x+.5)/w, (y+.5)/h, phase);
            const i=offset+y*stride+4*x;
            pixels[i]=r; pixels[i+1]=green; pixels[i+2]=blue; pixels[i+3]=Math.round(255*clamp(a));
        }
    }
    const png=Buffer.concat([Buffer.from("89504e470d0a1a0a","hex"),
        chunk("IHDR",Buffer.concat([word(width),word(height),Buffer.from([8,6,0,0,0])])),
        chunk("IDAT",zlib.deflateSync(pixels,{level:9})),chunk("IEND",Buffer.alloc(0))]);
    const meta = "NOVAFX 1\n"+header+"\ncolumns="+columns+"\ndurations="+Array(frames).fill(92).join(",")+"\n\n";
    const result=Buffer.concat([Buffer.from(meta),png]);
    if (result.length > 4194304) throw Error('File too large');
    fs.writeFileSync(name+".novafx",result,{flag:"wx"});
}

// Layered ribbons at the edge of a fixed-height input band.
bake("aurora-row",320,100,"anchor=background\ntarget=main_row\nband_height=76",(u,v,t)=>{
    const p=t+u*6.2, m=.5+.5*Math.sin(t-u*10);
    const a=v-.077-.035*Math.sin(p)-.013*Math.sin(2*p+u*8);
    const b=1-v-.104-.029*Math.sin(p*2);
    return [65+86*m,235-98*m,252,clamp(Math.min(u,1-u)*20)*
        (.66*g(a/.012)+.42*g(a/.10)+.32*g(b/.07)+.4*g(b/.013))];
});

// Sparse trails inside the candidate list. Use a tall viewport so the
// horizontal and vertical layouts both crop without stretching the trails.
bake("tide-list",400,360,"anchor=background\ntarget=candidate_list\nviewport=1\nband_height=80",(u,v,t)=>{
    const x=400*u, y=360*v;
    const a=Math.sin(x*.034-t)*9+3*Math.sin(x*.075+t);
    const d=Math.sin((y-a-t*28/tau)*Math.PI/28);
    const k=.5+.5*Math.cos(.05*x+y*.017+t);
    const intensity=.14+.23*k+.23*g(d/.21)*(.5+.5*k)+.09*g(d/.46);
    return [41,113,193,Math.round(intensity*48)/48];
});

// A luminous inside edge leaves the original highlighter and glyphs legible.
bake("comet-current",144,64,"anchor=glide\ntarget=current\ntravel_ms=240",(u,v,t)=>{
    const x=144*u,y=64*v;
    const rx=Math.abs(x-72)-60,ry=Math.abs(y-32)-20;
    const d=9-Math.hypot(Math.max(0,rx),Math.max(0,ry))-Math.min(Math.max(rx,ry),0);
    const comet=Math.pow((1+Math.cos(t-Math.atan2(y-32,x-72)))/2,8);
    return [255,188+61*comet,66+75*comet,clamp(d+1)*(.82*g(d/1.7)+.2*g(d/8)+.1+.37*comet*g(d/8))];
});
