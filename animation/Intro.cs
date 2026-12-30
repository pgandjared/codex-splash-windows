using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.IO;
class Intro {
    const double Pi=Math.PI, TAU=2*Pi;
    static double Ease(double x){return x<0?0:x>1?1:x*x*(3-2*x);}
    static double Smooth(double t,double a,double b){return Ease((t-a)/(b-a));}
    static double Out(double t,double a,double b){return 1-Math.Pow(1-Math.Min(Math.Max(0,(t-a)/(b-a)),1),3);}
    static double S(double t){return Math.Sin(t);}
    static double C(double t){return Math.Cos(t);}
    static int w,h;static double sc;
    struct ColorF{
        public float r,g,b;
        public ColorF(double R,double G,double B){r=(float)R;g=(float)G;b=(float)B;}
        public void Add(ColorF a,float k){r+=a.r*k;g+=a.g*k;b+=a.b*k;}
    }
    static ColorF[] px;
    static void Dot(double xx,double yy,ColorF c,double val){
        if(val<0.00001)return;
        float x=(float)(w*.5+xx*sc),y=(float)(h*.5+yy*sc);
        int ix=(int)x,iy=(int)y;
        if(ix<1||ix>=w-2||iy<1||iy>=h-2)return;
        float u=x-ix,v=y-iy,k=(float)(val*sc);
        int p=ix+iy*w; px[p].Add(c,k*(1-u)*(1-v));px[p+1].Add(c,k*u*(1-v));px[p+w].Add(c,k*(1-u)*v);px[p+w+1].Add(c,k*u*v);
    }
    static int[] ww,hh;
    static ColorF[][] layers;
    static void Bloom(){
        for (int n=1;n<layers.Length;n++){
            int xw=ww[n],yh=hh[n],pw=ww[n-1];ColorF[] p=layers[n],q=layers[n-1];
            Parallel.For(0,yh,y=>{
                int j=y*pw*2;
                for(int i=y*xw,k=i+xw;i<k;i++,j+=2){
                    ColorF a=q[j],b=q[j+1],c=q[j+pw],d=q[j+pw+1];
                    p[i].r=(a.r+b.r+c.r+d.r)*.25f;p[i].g=(a.g+b.g+c.g+d.g)*.25f;p[i].b=(a.b+b.b+c.b+d.b)*.25f;
                }
            });
        }
        for(int n=layers.Length-1;n>0;n--){
            int xw=ww[n-1],yh=hh[n-1],cw=ww[n];
            ColorF[] p=layers[n-1],q=layers[n];
            float weight=n==1?.59f:1.11f;
            Parallel.For(1,yh-3,y=>{
                int j=(y-1)/2*cw;
                float u=weight*((y&1)==1?.75f:.25f),v=weight-u;
                ColorF a=q[j],b=q[j+cw];
                float r=a.r*u+b.r*v,g=a.g*u+b.g*v,t=a.b*u+b.b*v;
                for(int i=y*xw+1,k=i+2*(cw-1);i<k;i+=2){
                    j++;a=q[j];b=q[j+cw];
                    float rr=a.r*u+b.r*v,gg=a.g*u+b.g*v,tt=a.b*u+b.b*v;
                    p[i].r+=.75f*r+.25f*rr; p[i].g+=.75f*g+.25f*gg; p[i].b+=.75f*t+.25f*tt;
                    p[i+1].r+=.25f*r+.75f*rr;p[i+1].g+=.25f*g+.75f*gg;p[i+1].b+=.25f*t+.75f*tt;
                    r=rr;g=gg;t=tt;
                }
            });
        }
    }
    static void Title(double t, float strength){
        using(Bitmap bmp=new Bitmap((int)(740*sc),(int)(230*sc),PixelFormat.Format32bppArgb))
        using(Graphics g=Graphics.FromImage(bmp))
        using(FontFamily font=new FontFamily("Segoe UI Semibold")){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TranslateTransform(360*(float)sc,115*(float)sc);g.ScaleTransform(.95f*(float)sc,.95f*(float)sc);
            double progress=Smooth(t,.24,.73),fall=Smooth(t,3.44,4);
            float sx=(float)(-49-161*progress);
            using(Pen pen=new Pen(Color.FromArgb(255,132,220,255),13)){
                pen.LineJoin=LineJoin.Round;pen.StartCap=LineCap.Round;pen.EndCap=LineCap.Round;
                float a=(float)Out(t,0,.29),b=(float)Out(t,.1,.39),c=(float)Out(t,.22,.55);
                if(a>0)g.DrawLine(pen,sx,-29,sx+34*a,-29+29*a);
                if(b>0)g.DrawLine(pen,sx+34,0,sx+34-34*b,29*b);
                if(c>0)g.DrawLine(pen,sx+49,29,sx+49+43*c,29);
            }
            string label="Codex";
            float tx=-86;
            for(int i=0;i<5;i++){
                double rise=Out(t,.63+.066*i,1.10+.066*i);
                using(GraphicsPath path=new GraphicsPath()){
                    path.AddString(label.Substring(i,1),font,0,123,new PointF(0,0),StringFormat.GenericTypographic);
                    RectangleF box=path.GetBounds();float dx=tx-box.Left;
                    using(Matrix m=new Matrix()){
                        m.Translate(dx,-91+(float)(24*(1-rise)-fall*16));path.Transform(m);
                    }
                    using(Brush brush=new SolidBrush(Color.FromArgb((int)(255*rise),255,255,255)))g.FillPath(brush,path);
                    tx+=box.Width+new float[]{7,7,8,3,0}[i];
                }
            }
            BitmapData data=bmp.LockBits(new Rectangle(0,0,bmp.Width,bmp.Height),ImageLockMode.ReadOnly,bmp.PixelFormat);
            byte[] bytes=new byte[data.Stride*bmp.Height];Marshal.Copy(data.Scan0,bytes,0,bytes.Length);bmp.UnlockBits(data);
            int x0=(w-bmp.Width)/2,y0=(h-bmp.Height)/2;
            for(int y=0;y<bmp.Height;y++){
                int p=(y0+y)*w+x0;
                for(int i=y*data.Stride,j=p;j<p+bmp.Width;j++,i+=4){
                    if(bytes[i+3]==0)continue;
                    float a=bytes[i+3]/255f*strength;
                    ColorF q=px[j];q.r+=a*(bytes[i+2]>192?2.9f:.37f);q.g+=a*(bytes[i+2]>192?3.5f:1.4f);q.b+=a*(bytes[i+2]>192?4f:3.1f);px[j]=q;
                }
            }
        }
    }
    static void Ribbon(double t){
        double p=Out(t,.10,1.33), finish=Smooth(t,3.04,4),spin=1.31*t+.29*S(1.2*t);
        double s=(.27+.73*p+.13*finish);
        double tilt=-.27+.062*S(t*1.64)+.49*(1-p);
        double co=C(tilt),si=S(tilt);
        Random rng=new Random(512);
        for(int line=0;line<278;line++){
            double u=rng.NextDouble(),phi=u*TAU;
            bool dust=line>=190;
            double jitter=rng.NextDouble(),baseR=1+(jitter-.5)*(dust?.44:.013);
            double theta=rng.NextDouble()*TAU;
            double rate=(rng.NextDouble()+.2)*.73;
            double peak=Math.Pow(rng.NextDouble(),6)*.23+.016;
            double intensity=peak*(1-finish*.98)*Smooth(t,.09,.49);
            int n=dust?42:(int)(2940*sc);
            double phase=spin+phi;
            double wind=rate*t+theta;
            for(int j=0;j<n;j++){
                double a=j*TAU/n+wind;
                double x=C(a),y=S(a);
                double wobble=S(2*a+spin*.89), turn=a*3-spin*1.2;
                double r=(baseR+.074*S(phi+turn)+.027*wobble+.022*C(phase+2*a)) * s;
                double xx=488*r*x, yy=255*r*y+s*(41*S(phi+turn)+23*C(phase+a*2)+33*S(a*3+.47*spin));
                double f=.5+.5*C(2*a-2*spin+.53*phi+.5);
                double col=.5+.5*S(a-1.5*spin+phi*.69);
                double lum=.105+.895*f*f*f;
                double pulse=Smooth(t,.08+.38*(1-x*x),.49+.38*(1-x*x));
                double val=lum*intensity*pulse*1.44;
                ColorF c=new ColorF(.114+.148*col,.39+.55*(1-col),1.55);
                if(dust) {
                    val*=rng.NextDouble()*21*sc;
                    yy+=s*(rng.NextDouble()-.5)*150;
                    xx+=s*(rng.NextDouble()-.5)*180;
                }
                double xx1=xx*co-yy*si,yy1=xx*si+yy*co; val*=Smooth(xx1*xx1/67000+yy1*yy1/10700, .85,1.58);
                Dot(xx1,yy1,c,val);
                if(dust&&val>.03){
                    for(int k=0;k<8;k++){
                        double len=(k-3.5)*.35;
                        Dot(xx1-len*y,yy1+len*x*.75,c,val*.62);
                    }
                }
            }
        }
    }
    static byte[] tone=new byte[65536];
    static byte Tone(float v){
        return tone[Math.Min((int)(v*8192f),65535)];
    }
    static byte[] frame;
    static void Composite(double t){
        float intensity=(float)(Smooth(t,0,.13)*(1-Smooth(t,3.39,3.985)));
        Parallel.For(0,h,y=>{
            for(int j=w*y,k=j*3;j<w*(y+1);j++,k+=3){
                ColorF q=px[j];frame[k]=Tone(q.r*intensity);frame[k+1]=Tone(q.g*intensity);frame[k+2]=Tone(q.b*intensity);
            }
        });
    }
    static void Main(string[] args){
        w=int.Parse(args[0]);h=w*9/16;sc=w/1920d;
        layers=new ColorF[w>=1920?8:7][];ww=new int[layers.Length];hh=new int[layers.Length];
        for(int i=0;i<layers.Length;i++){ww[i]=w>>i;hh[i]=h>>i;layers[i]=new ColorF[ww[i]*hh[i]];}
        px=layers[0];frame=new byte[px.Length*3];
        for(int i=0;i<tone.Length;i++)tone[i]=(byte)Math.Round(255*(1-Math.Exp(-i/8192d)));
        int count=int.Parse(args[1]);
        Stream stream=Console.OpenStandardOutput();
        for(int n=0;n<count;n++){
            double t=count==1?double.Parse(args[2],System.Globalization.CultureInfo.InvariantCulture):4d*n/count;
            Array.Clear(px,0,px.Length);
            Ribbon(t);Title(t,.028f);Bloom();Title(t,.972f);Composite(t);stream.Write(frame,0,frame.Length);
            if(n%24==0)Console.Error.WriteLine("frame "+n+" "+DateTime.Now);
        }
    }
}
