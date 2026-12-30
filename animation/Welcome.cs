// Vector motion artwork for the Codex Splash launcher. Coordinates in a 720 x 405 artboard.
// The ribbons are drawn with cubic curves and explicit nib pressures, no font/image dependencies.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Globalization;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

class Welcome {
    const double Pi=Math.PI, Tau=2*Pi;
    const int Frames=450;
    static int W,H;
    static double scale;
    static double Sat(double u){ return u<=0?0:u>=1?1:u; }
    static double Ease(double u){ u=Sat(u);return u*u*(3-2*u); }
    static double Soft(double t,double a,double b){return Ease((t-a)/(b-a));}
    static double L(double x,double y,double v){return x+(y-x)*v;}
    static double S(double a){return Math.Sin(a);}
    static double C(double a){return Math.Cos(a);}
    struct Pt {
        public double x,y,d;
        public Pt(double x, double y,double d){this.x=x; this.y=y; this.d=d;}
        public static Pt Mix(Pt a,Pt b,double f){return new Pt(L(a.x,b.x,f),L(a.y,b.y,f),L(a.d,b.d,f));}
        public double Dist(Pt q){return Math.Sqrt((q.x-x)*(q.x-x)+(q.y-y)*(q.y-y));}
    }
    sealed class Pen {
        public readonly List<Pt> dots=new List<Pt>();
        public readonly List<double> times=new List<double>();
        public double length;
        public Pen(double x,double y,double d){Add(new Pt(x,y,d));}
        public void Add(Pt b){
            if(dots.Count>0)length+=dots[dots.Count-1].Dist(b);
            times.Add(length);
            dots.Add(b);
        }
        public Pen B(double a,double b,double c,double d,double x,double y,double w){
            var p=dots[dots.Count-1];
            int n=(int)Math.Ceiling((p.Dist(new Pt(a,b,0))+new Pt(a,b,0).Dist(new Pt(c,d,0))+
                new Pt(c,d,0).Dist(new Pt(x,y,0)))/1.42)+2;
            for(int i=1;i<=n;i++){
                double u=i/(double)n, v=1-u;
                Add(new Pt(v*v*v*p.x+3*u*v*v*a+3*u*u*v*c+u*u*u*x,
                    v*v*v*p.y+3*u*v*v*b+3*u*u*v*d+u*u*u*y,L(p.d,w,Ease(u))));
            }
            return this;
        }
        public Pt Trace(double progress,double from=0) {
            double a=length*Sat(from), b=length*Sat(progress);
            Pt tip=dots[0];
            if(b<=a)return tip;
            for(int i=1;i<times.Count;i++){
                if(times[i]<a || times[i]==times[i-1])continue;
                double f=1.0/(times[i]-times[i-1]);
                Pt p=Pt.Mix(dots[i-1],dots[i],Sat((a-times[i-1])*f));
                tip=Pt.Mix(dots[i-1],dots[i],Sat((b-times[i-1])*f));
                Ribbon(p,tip);
                if(times[i]>=b)break;
            }
            return tip;
        }
    }
    static Pen w,e,to,bar,cap,codex,cross,tail,arrow,dash;
    static void Lettering(){
        // Welcome. Long hairlines, broad pressure on the descenders, rounded turns.
        w=new Pen(91,246,.35)
          .B(103,247,105,205,119,196,3.7)
          .B(123,193,127,195,126,201,5.1)
          .B(125,214,113,244,114,254,8.0)
          .B(115,264,125,256,130,248,5.3)
          .B(141,232,150,205,156,206,3.4)
          .B(161,207,151,229,148,245,7.7)
          .B(145,262,154,263,163,251,6.1)
          .B(176,235,190,197,183,194,3.1)
          .B(177,191,168,209,170,225,4.7)
          .B(171,237,178,246,188,245,3.2);
        e=new Pen(188,245,3.2)
          .B(201,243,208,228,198,230,5.0)
          .B(190,231,180,247,184,254,7.8)
          .B(188,262,202,255,209,244,4.3)
          .B(227,221,238,195,231,194,3.5)
          .B(224,192,204,231,204,248,7.8)
          .B(204,263,217,259,225,243,4.0)
          .B(230,234,236,231,240,233,5.3)
          .B(242,235,241,237,240,237,5.2)
          .B(235,231,220,247,225,254,7.9)
          .B(229,262,242,254,250,240,4.1)
          .B(256,230,262,229,265,234,4.8)
          .B(269,240,261,258,252,257,6.3)
          .B(242,256,249,233,260,232,7.0)
          .B(266,231,266,239,272,240,3.5)
          .B(276,241,282,236,286,232,2.9)
          .B(284,240,280,250,277,256,7.9)
          .B(284,242,295,231,300,233,4.3)
          .B(304,236,295,249,293,256,7.6)
          .B(301,242,312,232,316,234,4.0)
          .B(321,237,308,251,313,256,7.0)
          .B(317,260,326,250,330,244,3.2)
          .B(337,246,349,232,342,231,4.9)
          .B(334,229,321,248,327,255,7.5)
          .B(333,262,346,253,351,249,3.6)
          .B(360,242,364,231,378,230,1.9);
        to=new Pen(378,230,1.9)
          .B(381,224,392,203,388,206,4.8)
          .B(385,209,368,242,369,252,7.4)
          .B(371,265,385,253,390,243,3.5)
          .B(395,233,403,228,408,233,4.3)
          .B(414,239,404,257,395,257,6.0)
          .B(385,256,393,233,403,232,6.9)
          .B(409,231,408,239,415,240,3.1)
          .B(422,241,437,230,444,222,1.3);
        bar=new Pen(366,231,.35).B(372,230,382,230,387,229,4.3).B(391,229,395,228,397,227,.55);
        // The open counter of the capital C joins the smaller 'o'.
        cap=new Pen(480,211,.75)
          .B(490,209,488,185,471,192,3.6)
          .B(457,197,436,224,438,244,8.6)
          .B(439,260,454,266,471,256,6.6)
          .B(480,251,486,245,491,239,3.7);
        codex=new Pen(491,239,3.7)
          .B(495,233,502,230,505,233,4.3)
          .B(511,239,502,258,492,257,6.3)
          .B(483,256,490,233,501,232,7.0)
          .B(506,231,506,240,513,240,3.2)
          .B(517,240,524,235,528,233,3.6)
          .B(513,234,505,259,518,257,7.5)
          .B(533,254,563,189,557,190,4.0)
          .B(552,188,527,235,528,250,8.4)
          .B(528,264,540,255,545,244,4.1)
          .B(560,242,567,225,557,229,5.0)
          .B(548,231,538,248,543,254,7.9)
          .B(550,264,565,248,572,239,3.8)
          .B(576,234,579,231,581,232,3.2)
          .B(586,233,585,250,593,256,7.4)
          .B(598,260,604,252,609,246,3.4);
        cross=new Pen(573,258,4.0).B(578,252,594,237,601,231,3.0).B(604,229,606,229,607,230,.6);
        tail=new Pen(609,246,3.4)
          .B(619,234,630,226,632,234,1.6)
          .B(637,251,586,278,545,273,2.7);
        arrow=new Pen(-19,-13,3.8).B(-17,-12,-7,-3,-6,0,4.9).B(-7,3,-17,11,-19,13,4.8);
        dash=new Pen(1,12,3.9).B(4,12,14,12,20,12,4.9);
    }

    static byte[] img;
    static float[] alpha;
    static int l,r,top,bot;
    static double dx,dy,k;
    static void Layer(double x=0,double y=0,double zoom=1){
        dx=x*scale;dy=y*scale+(H-405*scale)*.5;k=scale*zoom;
        l=W;r=0;top=H;bot=0;
    }
    static void Ribbon(Pt p,Pt q){
        float ax=(float)(p.x*k+dx),ay=(float)(p.y*k+dy),bx=(float)(q.x*k+dx),by=(float)(q.y*k+dy);
        float ra=(float)(p.d*k*.5),rb=(float)(q.d*k*.5), pad=Math.Max(ra,rb)+1.3f;
        int x0=Math.Max(0,(int)(Math.Min(ax,bx)-pad)),x1=Math.Min(W,(int)(Math.Max(ax,bx)+pad+1));
        int y0=Math.Max(0,(int)(Math.Min(ay,by)-pad)),y1=Math.Min(H,(int)(Math.Max(ay,by)+pad+1));
        if(x0>=x1 || y0>=y1)return;
        if(l>x0)l=x0; if(r<x1)r=x1;if(top>y0)top=y0;if(bot<y1)bot=y1;
        float ux=bx-ax,uy=by-ay,iv=1/(ux*ux+uy*uy+.0000001f);
        for(int y=y0;y<y1;y++){
            float ry=y+.5f-ay;
            for(int x=x0,j=W*y+x0;x<x1;x++,j++){
                if(alpha[j]==1f)continue;
                float rx=x+.5f-ax;
                float f=(rx*ux+ry*uy)*iv;
                if(f<0)f=0;else if(f>1)f=1;
                float u=rx-f*ux,v=ry-f*uy;
                float a=.5f+((ra+(rb-ra)*f)-(float)Math.Sqrt(u*u+v*v))*.82f;
                if(a>alpha[j])alpha[j]=a>1f?1f:a;
            }
        }
    }
    struct RGB{
        public float r,g,b;
        public RGB(double r,double g,double b){this.r=(float)r;this.g=(float)g;this.b=(float)b;}
        public void Tint(double f, double x,double y,double z){
            r+=(float)(f*(x-r));g+=(float)(f*(y-g));b+=(float)(f*(z-b));
        }
        public static RGB Mix(RGB a,RGB b,float f){
            return new RGB(a.r+f*(b.r-a.r),a.g+f*(b.g-a.g),a.b+f*(b.b-a.b));}
    }
    static int[] Palette={0x3f62bb,0x6950c7,0xa64eae,0xd45e87,0xe87574,0x218999,0x3473c7,0x5b55c0};
    static double[] Steps={65,166,255,343,392,452,539,634};
    static RGB Ink(int hex){return new RGB(hex>>16,(hex>>8)&255,hex&255);}
    static RGB Spectrum(double x){
        for(int i=1;i<Steps.Length;i++)if(x<=Steps[i])return RGB.Mix(Ink(Palette[i-1]),Ink(Palette[i]),(float)Soft(x,Steps[i-1],Steps[i]));
        return Ink(Palette[Palette.Length-1]);
    }
    static void Blend(double strength,double t, int mode=0,double off=0){
        if(l>=r || top>=bot)return;
        var columns=new RGB[W];
        for(int i=l;i<r;i++){
            double x=i/scale;
            if(mode==0) columns[i]=Spectrum(x+6*S(x*.016+t*1.55));
            else if(mode==1) columns[i]=Spectrum(488+(x-off)*1.59+12*C(t*5));
            else{
                double u=(x-off)*.012+t*2.6;
                columns[i]=new RGB(115+57*S(u),97+32*C(u*1.7),182+30*C(u));
            }
        }
        Parallel.For(top,bot,y=>{
            float v=(float)(1.0+.068*(H*.5-y)/scale/70.0);
            for(int i=l+y*W,x=l;x<r;x++,i++){
                float a=alpha[i]*(float)strength;
                if(a<=0) {alpha[i]=0;continue;}
                alpha[i]=0;
                int j=i*3;
                var c=columns[x];
                img[j]=(byte)(.5f+img[j]*(1-a)+c.b*v*a);
                img[j+1]=(byte)(.5f+img[j+1]*(1-a)+c.g*v*a);
                img[j+2]=(byte)(.5f+img[j+2]*(1-a)+c.r*v*a);
            }
        });
    }
    static double Pool(double x,double y,double a,double b,double u,double v){
        a=(x-a)/u;b=(y-b)/v;
        return Math.Exp(-a*a-b*b);
    }
    static RGB Field(double x,double y,double t){
        double u=Tau*t/7.5;
        RGB z=new RGB(241,244,251);
        z.Tint(.93*Pool(x,y,.036+.075*C(u+.5),.095+.11*S(u),.355,.45),178,212,255);
        z.Tint(.51*Pool(x,y,.30-.06*S(u),.26+.13*C(u),.28,.37),209,205,249);
        z.Tint(.84*Pool(x,y,.12+.14*S(u),1.02-.04*C(u),.392,.39),202,184,249);
        z.Tint(.90*Pool(x,y,.9+.065*C(u),0+.095*S(u+1),.35,.39),255,202,208);
        z.Tint(.73*Pool(x,y,1.0-.035*S(u),.38+.035*C(u),.29,.315),255,234,211);
        z.Tint(.89*Pool(x,y,.87+.1*C(u+.6),.91+.12*S(u),.33,.39),158,230,221);
        z.Tint(.46*Pool(x,y,.66-.16*C(u),1+.07*S(u),.28,.36),197,223,250);
        z.Tint(.56*Pool(x,y,.51-.04*C(u),.48+.055*S(u+.3),.21,.32),255,253,250);
        z.Tint(.52*Soft(t,6.63,7.11)*(1-Soft(t,7.11,7.5)),255,255,255);
        return z;
    }
    static float[] grain;
    static void Sky(double t){
        const int n=120,m=68;
        var dots=new RGB[(n+1)*(m+1)];
        Parallel.For(0,m+1,j=>{
          for(int i=0;i<=n;i++)dots[j*(n+1)+i]=Field(i/(double)n,j/(double)m,t);
        });
        Parallel.For(0,H,y=>{
            double gy=y*(double)m/H; int row=(int)gy;
            float f=(float)(gy-row);
            int x0=0;
            RGB p=RGB.Mix(dots[row*(n+1)],dots[(row+1)*(n+1)],f);
            for(int a=1;a<=n;a++){
                int j=row*(n+1)+a, x1=a*W/n;
                RGB q=RGB.Mix(dots[j],dots[j+n+1],f);
                float inv=1f/(x1-x0),db=(q.b-p.b)*inv,dg=(q.g-p.g)*inv,dr=(q.r-p.r)*inv;
                float rr=p.r,gg=p.g,bb=p.b;
                for(int x=x0,s=(W*y+x0)*3;x<x1;x++,s+=3){
                    float d=grain[(x&255)+((y&255)<<8)];
                    img[s]=(byte)(bb+d); img[s+1]=(byte)(gg+d); img[s+2]=(byte)(rr+d);
                    rr+=dr;gg+=dg;bb+=db;
                }
                p=q;x0=x1;
            }
        });
    }
    // Six tangent lobes define the cloud. Secondary contours follow it in depth.
    static void Cloud(double f,double phase,double d,double radius,double angle=0){
        if(f<=0)return;
        int steps=Math.Min(1600,Math.Max(192,(int)(radius*k*1.45)));
        Pt last=new Pt();
        for(int i=0;i<=Math.Ceiling(steps*f);i++){
            double h=Math.Min(f,i/(double)steps);
            double a=phase+h*Tau;
            double local=(a-Pi/12.0+Tau*3+Pi/6)%(Pi/3.0)-Pi/6;
            double c=.477*C(local);
            double r=(c+Math.Sqrt(.523*.523-.477*.477+c*c))*radius;
            var next=new Pt(C(a+angle)*r,S(a+angle)*r,d*(1+.08*S(a*3+.6)));
            if(i!=0)Ribbon(last,next); last=next;
        }
    }
    static void Seal(double t,double size,double x,double y,double opacity,double complete,double v,double ripple=0){
        Layer(x,y,size);
        Cloud(complete,Pi*.50,4.1,46,ripple);
        if(v>0) {
            arrow.Trace(Soft(v,0,.61));
            dash.Trace(Soft(v,.61,1));
        }
        Blend(opacity,t,1,x);
    }
    static double Move(double t,double a,double b) {
        double u=Sat((t-a)/(b-a));return .68*u+.32*Ease(u);
    }
    static void Frame(double t){
        Sky(t);
        // A stationary first frame doubles as the launcher's pre-roll for a warm start.
        double intro=Soft(t,.10,.57);
        if(intro<1) Seal(t,.78+.045*intro,360,202-12*intro,1-intro,1,1);
        if(t>.21 && t<5.31) {
            Layer(-1,-24,1);
            w.Trace(Move(t,.21,.94));
            e.Trace(Move(t,.94,1.96));
            to.Trace(Move(t,1.96,2.29));
            bar.Trace(Move(t,2.29,2.38));
            cap.Trace(Move(t,2.42,2.77));
            codex.Trace(Move(t,2.77,3.51));
            cross.Trace(Move(t,3.51,3.60));
            Blend(1-Soft(t,4.54,5.12),t);
            Layer(-1,-24,1);
            tail.Trace(Move(t,3.62,4.1),Soft(t,4.88,5.24));
            Blend(1-Soft(t,5.02,5.31),t);
        }
        double travel=Soft(t,5.07,5.91), cx=L(544,360,travel), cy=L(206,202.5,travel)-7*S(travel*Pi);
        double complete=Move(t,4.1,5.07);
        double sy=1+.09*travel;
        if(t>=4.1 && t<6.49) {
            Seal(t,sy,cx,cy,1-Soft(t,6.19,6.48),complete,Move(t,5.07,5.72));
        }
        if(t>=6.1){
            double z=Sat((t-6.10)/1.4);
            for(int j=9;j>=0;j--){
                double q=z*z*(5.7-2.01*z)-j*.272;
                double rad=50.14*Math.Exp(q);
                if(rad>580)continue;
                double op=Soft(z,.078+j*.012,.24+j*.02)*(1-Soft(z,.695,.975))*(1-Soft(rad,391,505))*(1-.052*j);
                if(op<.004) continue;
                Layer(360,202.5);
                Cloud(1,Pi*.50,Math.Max(.53,rad*(.051-j*.0032)),rad,.69*z*z-j*.046);
                Blend(op,t+j*.079,2,360);
            }
        }
    }
    static void OutputImage(string path){
        using(var b=new Bitmap(W,H,PixelFormat.Format24bppRgb)){
            var d=b.LockBits(new Rectangle(0,0,W,H),ImageLockMode.WriteOnly,PixelFormat.Format24bppRgb);
            Marshal.Copy(img,0,d.Scan0,img.Length);
            b.UnlockBits(d); b.Save(path,ImageFormat.Png);
        }
    }
    static int Main(string[] args){
        Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        W=int.Parse(args[0]);H=(W==2560 ? W : W*9/16);scale=W/720.0;
        img=new byte[W*H*3]; alpha=new float[W*H]; grain=new float[65536];
        var rand=new Random(479);
        for(int i=0;i<grain.Length;i++)grain[i]=(float)(.50+.76*(rand.NextDouble()+rand.NextDouble()-1));
        Lettering();
        if(args.Length>1){
            for(int j=1;j<args.Length;j++) {
                Frame(double.Parse(args[j]));OutputImage("frame-"+args[j]+".png");
            }
            return 0;
        }
        var sw=Stopwatch.StartNew();
        using(var pipe=Console.OpenStandardOutput()){
            for(int j=0;j<Frames;j++){
                Frame(j/60.0);
                pipe.Write(img,0,img.Length);
                if(j%60==0) Console.Error.WriteLine(j+" frames, "+sw.ElapsedMilliseconds+" ms");
            }
        }
        return 0;
    }
}
