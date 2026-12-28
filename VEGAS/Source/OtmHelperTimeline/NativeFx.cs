using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using ScriptPortal.Vegas;

namespace OtmTimeline {
 // Work on the copy only. The original chain and pan/crop remain independent.
 internal sealed class NativeFx {
    readonly Vegas host;
    readonly DeskPlan plan;
    readonly HashSet<string> mapped=new HashSet<string>(), warnings=new HashSet<string>();
    readonly Dictionary<string,PlugInNode> nodes=new Dictionary<string,PlugInNode>();
    VideoEvent ev;
    int lo,hi;
    OFXEffect ofx;
    public NativeFx(Vegas host,DeskPlan p){this.host=host;plan=p;}
    public string Report(){
        var s=mapped.Count==0?"":"\n事件 FX · "+String.Join("、",mapped);
        if(warnings.Count!=0)s+="\n注意 · "+String.Join("；",warnings);
        return s;
    }
    void Add(string id,string label){
        PlugInNode n;
        if(!nodes.TryGetValue(id,out n)){
            n=host.VideoFX.GetChildByUniqueID("{Svfx:com.vegascreativesoftware:"+id+"}");
            if(n==null||!n.IsOFX||n.IsDisabled)throw new Exception("当前 VEGAS 缺少原生 "+label+"，已取消整次回传。");
            nodes.Add(id,n);
        }
        var effect=new Effect(n);
        ev.Effects.Add(effect);
        effect.ApplyBeforePanCrop=false;
        ofx=effect.OFXEffect;
        mapped.Add(label);
    }
    T Param<T>(string name) where T:OFXParameter {
        var q=ofx.FindParameterByName(name) as T;
        if(q==null)throw new Exception(ofx.Label+" 缺少参数 "+name+"。已取消回传。");
        return q;
    }
    void Choice(string name,int index){
        var p=Param<OFXChoiceParameter>(name);
        p.Value=p.Choices[index];p.ParameterChanged();
    }
    double Limit(double x,double min,double max,string name){
        if(x<min-1e-7||x>max+1e-7)warnings.Add(name+" 超出范围，已限制到 VEGAS 上下限");
        return Math.Min(max,Math.Max(min,x));
    }
    Timecode At(int i){return ProjectTimecode.FromFrames(ev.Project,i-lo);}
    // Keep every change in slope, including the start and end of a plateau.
    static bool Same(double a,double b){return Math.Abs(a-b)<1e-8;}
    bool Vertex(int i,Func<int,double> f){
        return i==lo||i==hi-1||!Same(f(i+1)-f(i),f(i)-f(i-1));
    }
    bool Varies(Func<int,double> f){
        var x=f(lo);
        for(int i=lo+1;i<hi;i++)if(!Same(x,f(i)))return true;
        return false;
    }
    void Number(string name,Func<int,double> fn){
        var p=Param<OFXDoubleParameter>(name);
        double min=p.Min,max=p.Max;
        Func<int,double> f=i=>Limit(fn(i),min,max,name);
        p.Value=f(lo);
        if(!Varies(f)){if(!name.EndsWith("_0"))p.ParameterChanged();return;}
        p.IsAnimated=true;
        for(int i=lo;i<hi;i++)if(Vertex(i,f))p.SetValueAtTime(At(i),f(i));
        foreach(var k in p.Keyframes)k.Interpolation=OFXInterpolationType.Linear;
        if(!name.EndsWith("_0"))p.ParameterChanged();
    }
    void Pair(string name,int j){
        var p=Param<OFXDouble2DParameter>(name);
        var min=p.Min;var max=p.Max;
        Func<int,double> x=i=>Limit(plan.keys[i][j],min.X,max.X,name);
        Func<int,double> y=i=>Limit(plan.keys[i][j+1],min.Y,max.Y,name);
        Func<int,OFXDouble2D> val=i=>new OFXDouble2D{X=x(i),Y=y(i)};
        p.Value=val(lo);
        if(Varies(x)||Varies(y)){
            p.IsAnimated=true;
            for(int i=lo;i<hi;i++)if(Vertex(i,x)||Vertex(i,y))p.SetValueAtTime(At(i),val(i));
            foreach(var k in p.Keyframes)k.Interpolation=OFXInterpolationType.Linear;
        }
        if(!name.EndsWith("_0"))p.ParameterChanged();
    }
    void Motion(){
        var a=plan.keys;
        bool motion=false,free=false;int flipX=1,flipY=1;
        for(int i=lo;i<hi;i++){
            var t=a[i];
            motion|=!Same(t[0],.5)||!Same(t[1],.5)||!Same(t[2],1)||!Same(t[3],1)||!Same(t[4],0)||!Same(t[5],1);
            free|=!Same(t[2],t[3])||t[2]<0;
            if(t[2]< -2)flipX=-1;
            if(t[3]< -2)flipY=-1;
        }
        if(!motion&&plan.pre==0)return;
        if(plan.pre!=0){
            Add("pictureinpicture","画中画");
            Number("Scale",i=>1);Number("DistortionScaleY",i=>1);
            Number("Angle",i=>plan.pre%360);ofx.AllParametersChanged();
        }
        Add("pictureinpicture","画中画");
        if(flipX<0||flipY<0){
            Choice("KeepProportions",1);
            Number("Scale",i=>flipX);Number("DistortionScaleY",i=>flipY);
            ofx.AllParametersChanged();
            Add("pictureinpicture","画中画");
        }
        if(free)Choice("KeepProportions",1);
        Number("Scale",i=>a[i][2]*flipX);Number("DistortionScaleY",i=>a[i][3]*flipY);
        Pair("Location",0);
        Number("Angle",i=>a[i][plan.pre==0?4:12]);
        Number("Opacity",i=>a[i][5]);
        ofx.AllParametersChanged();
    }
    void Mask(DeskMask m){
        if(m==null)return;
        var a=plan.keys;
        Add("bzmasking","贝兹蒙板");
        // Sending ParameterChanged on an unfinished custom mask clears its live path.
        // Commit all mask fields together with AllParametersChanged below.
        var kind=Param<OFXChoiceParameter>("Type_0");kind.Value=kind.Choices[m.type];
        double dx=plan.fw,dy=plan.fh;
        if(m.type==3){
            // The native curve stores six newline-delimited numbers per anchor.
            // Use the mask's size sliders for independent animation of both axes.
            double mx=1,my=1;
            for(int i=lo;i<hi;i++){
                mx=Math.Max(mx,Math.Abs(a[i][8]));my=Math.Max(my,Math.Abs(a[i][9]));
            }
            dx=Math.Min(1/mx,Math.Max(.00001,dx));dy=Math.Min(1/my,Math.Max(.00001,dy));
            int sx=a[lo][8]<0?-1:1,sy=a[lo][9]<0?-1:1;
            var text=new StringBuilder();
            text.Append((m.vertices.Length/6).ToString(CultureInfo.InvariantCulture));
            for(int j=0;j<m.vertices.Length;j++){
                double z=m.vertices[j]*(j%2==0?sx/dx:sy/dy);
                text.Append('\n').Append(z.ToString("0.############",CultureInfo.InvariantCulture));
            }
            var path=Param<OFXCustomParameter>("AnchorList_0");path.Value=text.ToString();
            
        }
        Pair("Location_0",6);
        Number("Width_0",i=>Math.Abs(dx*a[i][8]));
        Number("Height_0",i=>Math.Abs(dy*a[i][9]));
        Number("Angle_0",i=>{double t=a[i][10]%360;return t>180?t-360:t< -180?t+360:t;});
        ofx.AllParametersChanged();
        if(m.stroke<=0)return;
        Add("layerdimensionality","层维度（近似描边）");
        Choice("GlowType",m.align);
        var color=Param<OFXRGBParameter>("GlowColor");
        color.Value=new OFXColor{R=m.rgb[0],G=m.rgb[1],B=m.rgb[2],A=1};color.ParameterChanged();
        Number("GlowAmount",i=>m.stroke*8*a[i][11]*(m.follow?Math.Max(Math.Abs(a[i][8]),Math.Abs(a[i][9])):1));
        ofx.AllParametersChanged();
    }
    public void Apply(VideoEvent item,int from,int to){
        ev=item;lo=from;hi=to;
        var a=plan.keys;
        int j=13;
        foreach(string type in plan.pixels){
            if(type=="flash"){
                Add("levels","色阶（近似闪光）");
                Number("InputStart",i=>a[i][j]);Number("InputEnd",i=>a[i][j+1]);
                Number("OutputStart",i=>a[i][j+2]);Number("OutputEnd",i=>a[i][j+3]);
                Number("Gamma",i=>a[i][j+4]);j+=5;
            }else{
                Add("linearblur","线性模糊（近似）");
                Number("Angle",i=>a[i][j]);Number("Amount",i=>a[i][j+1]);j+=2;
            }
            ofx.AllParametersChanged();
        }
        Motion();
        Mask(plan.mask);
    }
 }
}


