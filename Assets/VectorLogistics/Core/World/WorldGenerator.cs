using System;
using System.Linq;
namespace VectorLogistics.Core
{
    public static class WorldGenerator
    {

        // Version 3: seed-selected watersheds, ridge anchors/orientations, lakes and forest biomes.
        // The legacy stream is consumed unchanged so non-terrain random state is preserved.
        public const int MaximumHeightDm=1100;
        private const int Q=1024;
        internal static uint Hash(uint seed,int x,int y,int channel)
        {unchecked{uint h=seed^(uint)x*0x9E3779B9u^(uint)y*0x85EBCA6Bu^(uint)channel*0xC2B2AE35u;h^=h>>16;h*=0x7FEB352Du;h^=h>>15;h*=0x846CA68Bu;return h^(h>>16);}}
        private static int Smooth(int t){t=Math.Max(0,Math.Min(Q,t));return (int)((long)t*t*(3*Q-2*t)/(Q*Q));}
        private static int Noise(uint seed,int x,int y,int size,int channel)
        {
            int gx=x/size,gy=y/size,dx=Smooth(x%size*Q/size),dy=Smooth(y%size*Q/size);
            int a=(int)(Hash(seed,gx,gy,channel)%Q),b=(int)(Hash(seed,gx+1,gy,channel)%Q),c=(int)(Hash(seed,gx,gy+1,channel)%Q),d=(int)(Hash(seed,gx+1,gy+1,channel)%Q);
            int top=(a*(Q-dx)+b*dx)/Q,bottom=(c*(Q-dx)+d*dx)/Q;return (top*(Q-dy)+bottom*dy)/Q;
        }
        // A rigid world frame relocates the accepted starter corridor to one of four edges.
        // Coordinates in saves/commands stay canonical: road length, path ties and arrival ticks do not change.
        public static int QuarterTurns(uint seed) { return (int)(Hash(seed,0,0,131)%4); }
        public static Cell[] Generate(uint seed,out uint finalRng)
        {
            Legacy(seed,out finalRng);
            return Terrain(seed,128);
        }

        internal static Cell[] Terrain(uint seed,int size)
        {
            int scale=size/128;
            var cells=new Cell[size*size];
            int riverMode=(int)(Hash(seed,1,1,130)%4),riverBase=scale==1?43+(int)(Hash(seed,2,1,130)%42):114+(int)(Hash(seed,2,1,130)%62),lakeCount=1+(int)(Hash(seed,3,1,130)%3);
            for(int y=0;y<size;y++)for(int x=0;x<size;x++)
            {
                int ground=20+Noise(seed,x,y,23,1)*17/Q+Noise(seed,x,y,7,2)*4/Q,extra=0;
                for(int r=0;r<4;r++)
                {
                    int cx=(18+(int)(Hash(seed,r,0,91)%95))*scale,cy=(38+(int)(Hash(seed,r,1,91)%75))*scale;
                    int dx=x-cx,dy=y-cy,orientation=(int)(Hash(seed,r,2,91)%4);
                    int u=orientation==0?dx*Q:orientation==1?dy*Q:(dx+(orientation==2?dy:-dy))*Q*3/4;
                    int v=orientation==0?dy*Q:orientation==1?dx*Q:(dy+(orientation==2?-dx:dx))*Q*3/4;
                    v+=(Noise(seed,x,y,15,70+r)-Q/2)*4;
                    int length=18+(int)(Hash(seed,r,3,91)%19),ridgeWidth=9+(int)(Hash(seed,r,4,91)%10);
                    int along=Math.Max(0,Q-(int)((long)u*u/(length*length*Q))),across=Math.Max(0,Q-Math.Abs(v)/ridgeWidth);
                    across=Smooth(across);int peak=430+(int)(Hash(seed,r,5,91)%280)+Noise(seed,x,y,9,20+r)*150/Q+Noise(seed,x,y,4,40+r)*65/Q;
                    int profile=520+Noise(seed,Math.Abs(u/Q)+(int)(Hash(seed,r,6,91)%25),0,9,180+r)*650/Q;
                    extra=Math.Max(extra,(int)((long)peak*along*across*profile/((long)Q*Q*Q)));
                }
                int progress=riverMode%2==0?y:x;
                int axis=riverMode%2==0?x*Q:y*Q;
                if(riverMode>=2)axis+=(progress-size/2)*Q/3;
                int center=riverBase*Q+(Noise(seed,0,progress,19,30)-Q/2)*15;
                int distance=Math.Abs(axis-center),width=3300+(int)(Hash(seed,0,2,130)%1900);
                extra=extra*Smooth((distance-width)*Q/6500)/Q;
                int height=ground+extra;
                if(distance<width)height=ground*Smooth((distance-1400)*Q/(width-1400))/Q;
                for(int l=0;l<lakeCount;l++)
                {
                    int lx=(38+(int)(Hash(seed,l,2,31)%74))*scale,ly=(40+(int)(Hash(seed,l,3,31)%74))*scale;
                    int rx=7+(int)(Hash(seed,l,4,31)%8),ry=7+(int)(Hash(seed,l,5,31)%10);
                    int dx=x-lx+(Noise(seed,x,y,13,110+l)-Q/2)*5/Q,dy=y-ly+(Noise(seed,x,y,11,120+l)-Q/2)*4/Q;
                    int radial=(int)((long)dx*dx*Q/(rx*rx)+(long)dy*dy*Q/(ry*ry));
                    radial+=(Noise(seed,x,y,8,90+l)-Q/2)/3;
                    if(radial<2*Q){int shore=Smooth((radial-Q)*Q/Q);height=Math.Min(height,ground*Smooth((radial-Q/3)*Q/(Q*2/3))/Q+extra*shore/Q);}
                }
                // A graded apron protects the original exact construction cells without a cut cliff.
                int apron=Math.Max(Math.Max(0,x-32),Math.Max(12-y,y-27));
                if(apron<7)height=20+(height-20)*Smooth(apron*Q/7)/Q;
                height=Math.Min(MaximumHeightDm,Math.Max(0,height));
                bool forest=Noise(seed,x,y,17,155)>495&&Hash(seed,x,y,156)%100<64;
                Surface surface=height<=8?Surface.Water:height>100?Surface.Mountain:forest?Surface.Forest:Surface.Ground;
                if(x<=32&&y>=12&&y<=27){height=20;surface=Surface.Ground;}
                cells[y*size+x]=new Cell{HeightDm=height,Surface=surface};
            }
            if(!cells.Any(c=>c.Surface==Surface.Water)||!cells.Any(c=>c.Surface==Surface.Mountain)||!cells.Any(c=>c.Surface==Surface.Forest))throw new InvalidOperationException("GenerationInvariantFailed");
            return cells;
        }

        private static Cell[] Legacy(uint seed,out uint finalRng)
        {
            var rng=new DeterministicRandom(seed^0xA341316Cu);
            int[,] lattice=new int[17,17];
            for(int y=0;y<17;y++) for(int x=0;x<17;x++) lattice[y,x]=(int)(rng.Next()%41);
            var cells=new Cell[128*128];
            for(int y=0;y<128;y++) for(int x=0;x<128;x++)
            {
                int gx=x/8,gy=y/8,dx=x%8,dy=y%8;
                int h=(lattice[gy,gx]*(8-dx)*(8-dy)+lattice[gy,gx+1]*dx*(8-dy)+lattice[gy+1,gx]*(8-dx)*dy+lattice[gy+1,gx+1]*dx*dy)/64;
                int distance=Math.Abs(x-88)+Math.Abs(y-104);
                var surface=Surface.Ground;
                if(distance<18) { h=Math.Max(h,(18-distance)*30); surface=Surface.Mountain; }
                cells[y*128+x]=new Cell {HeightDm=h,Surface=surface};
            }
            int[] offsets=new int[17]; for(int y=0;y<17;y++) offsets[y]=(int)(rng.Next()%9)-4;
            for(int y=0;y<128;y++)
            {
                int offset=(offsets[y/8]*(8-y%8)+offsets[y/8+1]*(y%8))/8;
                for(int x=0;x<128;x++) if(Math.Abs(x-64-offset)<=2) cells[y*128+x].Surface=Surface.Water;
            }
            int radius=8+(int)(rng.Next()%5);
            for(int y=0;y<128;y++) for(int x=0;x<128;x++)
                if((x-96)*(x-96)+(y-48)*(y-48)<=radius*radius) cells[y*128+x].Surface=Surface.Water;
            for(int y=70;y<=103;y++) for(int x=16;x<=55;x++)
                if(cells[y*128+x].Surface==Surface.Ground && rng.Next()%100<45) cells[y*128+x].Surface=Surface.Forest;
            for(int y=12;y<=27;y++) for(int x=0;x<=32;x++) cells[y*128+x]=new Cell {HeightDm=20,Surface=Surface.Ground};
            finalRng=rng.State;
            if(!cells.Any(c=>c.Surface==Surface.Water) || !cells.Any(c=>c.Surface==Surface.Mountain) || !cells.Any(c=>c.Surface==Surface.Forest))
                throw new InvalidOperationException("GenerationInvariantFailed");
            return cells;
        }
    }
}
