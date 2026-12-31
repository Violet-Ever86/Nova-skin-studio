// Render a transparent viewport atlas offline with Node.js. This file is not part of the skin.
const fs = require("node:fs");
const zlib = require("node:zlib");
const w = 320, h = 400, frames = 32, columns = 8;
const stride = w * columns * 4 + 1;
const pixels = Buffer.alloc(stride * h * frames / columns);
const tau = 2 * Math.PI;
let seed = 17751;
function random() {
    seed = (1664525 * seed + 1013904223) >>> 0;
    return seed / 4294967296;
}
const stars = Array.from({length: 170}, () => [random()*w, random()*235, random(), random()]);
const sparkles = Array.from({length: 320}, () => [random()*w, random()*161, random(), random()]);
const fade = (x) => Math.min(1, Math.max(0, x));
const gauss = x => Math.exp(-x*x);
function draw(frame) {
    const t = frame / frames, phase = t * tau;
    const offset = (frame % columns) * w * 4 + 1 + Math.floor(frame / columns)*h*stride;
    function paint(x, y, r, g, b, opacity) {
        x = Math.floor(x); y = Math.floor(y);
        if (x < 0 || x >= w || y < 0 || y >= h) return;
        opacity *= fade(Math.min(x, w-1-x, y, h-1-y)/14)*fade((270-x)/52);
        if (opacity < .012) return;
        const p = offset + y * stride + x * 4;
        const old = (1-opacity) * pixels[p+3]/255, alpha = opacity + old;
        pixels[p] = (old*pixels[p] + opacity*r)/alpha;
        pixels[p+1] = (old*pixels[p+1] + opacity*g)/alpha;
        pixels[p+2] = (old*pixels[p+2] + opacity*b)/alpha;
        pixels[p+3] = Math.round(255*alpha);
    }
    for (let x = 0; x < w; ++x) {
        const line = 160 - 24*Math.sin(x*.023+phase) + 5*Math.sin(x*.08-phase);
        for (let y = 0; y < 240; ++y) {
            const glow = .3*gauss((y-line)/23) + .18*gauss((y-line-25)/6);
            paint(x, y, 50, 175, 228, Math.round(glow*42)/42);
            paint(x, y, 150, 88, 239, .29*gauss((y-line+28)/16));
        }
        const coast = 249 + 5*Math.cos(x*.051) + 6*Math.sin(x*.118) + 1.5*Math.cos(x*.44);
        for (let y=225; y<400; ++y) {
            if (y<coast) paint(x,y,228,148,109,.32*gauss((y-246)/12));
            else if(y<261) paint(x,y,15,34,67,.87);
            else paint(x,y,25,119,190,.52*gauss((y-248)/94));
        }
    }
    for(const [x,y,s,u] of stars) {
        const bright = (.64+.34*Math.sin(phase*(1+Math.floor(3*s))+u*tau))*(y>169?.45:1);
        for(let j=-3;j<=3;j++) for(let i=-3;i<=3;i++) {
            const peak = gauss(Math.hypot(i,j)/(.4+.9*s));
            const cross = i*j===0 && s>.94 ? gauss((i+j)/2.8) : 0;
            paint(x+i, y+j, 220, 240, 255, bright*Math.max(peak,cross));
        }
    }
    for(const [x,d,s,u] of sparkles) {
        const bright = (.44+.39*Math.sin(phase*(1+Math.floor(u*3))+s*tau));
        const a = bright*(.22+.67*gauss((x-200-8*Math.cos(d*.47+phase))/40));
        const width = 2 + u*8;
        for(let i=-10;i<=10;i++) paint(x+i+3*Math.cos(phase+u*tau),261+d,152+95*s,213,255,a*gauss(i/width));
    }
    for (const [start, delay, top] of [[300, .80, 130],[225,.36, 28]]) {
        const time = ((t+1-delay)%1)/.46;
        if (time > 1) continue;
        const x = start-177*time, y = top+130*time;
        const bright = Math.sin(time*Math.PI);
        for (let i=0;i<78;i++) for(let j=-2;j<=2;j++)
            paint(x+i,y-.735*i+j,255,220,163,bright*gauss(j/1.1)*Math.pow(1-i/78,2));
        for(let j=-5;j<=5;j++) for(let i=-5;i<=5;i++)
            paint(x+i,y+j,255,244,189,bright*gauss(Math.hypot(i,j)/2.7));
    }
}
for(let frame=0;frame<frames;frame++) draw(frame);
function u32(v) {
    const buf = Buffer.alloc(4);
    buf.writeUInt32BE(v >>> 0);
    return buf;
}
function chunk(name, data) {
    const bytes = Buffer.concat([Buffer.from(name), data]);
    return Buffer.concat([u32(data.length), bytes, u32(zlib.crc32(bytes))]);
}
const header = "NOVAFX 1\nanchor=background\ncolumns=8\nviewport=1\nband_height=76\ndurations=" +
    Array(frames).fill("110").join(",") + "\n\n";
const png = Buffer.concat([Buffer.from("89504e470d0a1a0a","hex"),
    chunk("IHDR",Buffer.concat([u32(w*columns),u32(h*frames/columns),Buffer.from([8,6,0,0,0])])),
    chunk("IDAT",zlib.deflateSync(pixels,{level:9})),chunk("IEND",Buffer.alloc(0))]);
const fx = Buffer.concat([Buffer.from(header),png]);
if (fx.length>4*1024*1024) throw Error("Atlas exceeds 4 MiB");
fs.writeFileSync(process.argv[2] ?? "meteor.novafx",fx,{flag:"wx"});
