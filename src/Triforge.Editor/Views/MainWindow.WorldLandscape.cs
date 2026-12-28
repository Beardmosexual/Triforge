namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // Both halves of a world keep the same immutable snapshot while a preview
    // is being built. The ordinary planner still supplies all routes and ramps.
    internal sealed record WorldGeography(int Coast=50,int Hills=50,int Rain=50,int Patches=50,
        int Rivers=1,int Breadth=100,int Bends=50,int[] Weights=null)
    {
        internal static readonly WorldGeography Standard=new();
        internal bool Valid=>Coast is >=0 and <=100 && Hills is >=0 and <=100 &&
            Rain is >=0 and <=100 && Patches is >=0 and <=100 && Rivers is >=0 and <=8 &&
            Breadth is >=75 and <=200 && Bends is >=0 and <=100 &&
            (Weights==null || Weights.Length==16 && Weights.All(n=>n is >=0 and <=300) &&
             Weights[2..10].Any(i=>i>0) && Weights[10..].Any(i=>i>0));

        internal double[] Bias(bool dark)
        {
            if(Weights==null)return null;
            var range=dark?Weights[10..]:Weights[2..10];
            if(range.All(n=>n==range[0]))return null;
            return Weights.Select(n=>n==0?double.NegativeInfinity:.15*Math.Log2(n/100d)).ToArray();
        }

        // Measure distance to each side of the original climate boundaries.
        // Bias moves the boundaries continuously instead of rolling tiles
        // independently. A disabled biome never wins, even on tiny islands.
        internal static int Choose(int original,double[] bias,double z,double m,double r,bool dark,int past,double heat)
        {
            if(bias==null)return original;
            int result=original;
            double best=double.NegativeInfinity;
            void Offer(int kind,double margin)
            {
                double score=margin+bias[kind];
                if(score>best || score==best && kind==original){best=score;result=kind;}
            }
            static double Min(double a,double b)=>Math.Min(a,b);
            static double Max(double a,double b)=>Math.Max(a,b);
            double inland=(z-.076)*2;
            if(!dark)
            {
                double low=Min(inland,.57-r),sand=Min(.32-m,m-.235),reeds=Min(m-.78,(.23-z)*2);
                Offer(2,Max(Min(inland,r-.81),Min(-inland,Min(.68-m,r-.69))));
                Offer(3,Min(inland,Min(r-.57,.81-r)));
                Offer(4,Min(-inland,m-.68));
                Offer(5,Min(low,reeds));
                Offer(6,Min(low,.235-m));
                Offer(7,Max(Min(-inland,Min(.68-m,.69-r)),Min(low,sand)));
                Offer(8,Min(low,Min(m-.60,-reeds)));
                Offer(9,Min(low,Min(.60-m,m-.32)));
            }
            else
            {
                double volcanic=past==15?1:Min(Min(r-.51,.57-m),Min((z-.05)*2,heat));
                double cooled=Min(-volcanic,.91-r),bog=Max((.08-z)*2,m-.71);
                double dry=Min(cooled,-bog),ruin=past is 6 or 7 or 13?.22:.25-m;
                double crystal=past is 2 or 14?.22:r-.55;
                Offer(15,volcanic);Offer(11,Min(-volcanic,r-.91));
                Offer(12,Min(cooled,bog));Offer(13,Min(dry,ruin));
                Offer(14,Min(dry,Min(-ruin,crystal)));Offer(10,Min(dry,Min(-ruin,-crystal)));
            }
            return result;
        }
    }

    internal sealed partial class Continent
    {
        internal WorldGeography Geography=WorldGeography.Standard;
        internal int Springs;
    }
}
