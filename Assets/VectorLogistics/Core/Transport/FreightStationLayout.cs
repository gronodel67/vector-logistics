using System.Collections.Generic;

namespace VectorLogistics.Core
{
    public static class FreightStationLayout
    {
        public static int Rotation(CellPos origin,CellPos access) => access.X>origin.X?1:access.Y>origin.Y?2:access.X<origin.X?3:0;
        public static CellPos Outward(int rotation)
        {
            switch(rotation%4){case 1:return new CellPos(1,0);case 2:return new CellPos(0,1);case 3:return new CellPos(-1,0);default:return new CellPos(0,-1);}
        }
        public static CellPos Side(int rotation)
        {
            var direction=Outward(rotation);
            int mirror=rotation>=4?-1:1;
            return new CellPos(direction.Y*mirror,-direction.X*mirror);
        }
        public static List<CellPos> Footprint(CellPos origin,int rotation)
        {
            var direction=Outward(rotation);var side=Side(rotation);
            var access=new CellPos(origin.X+direction.X,origin.Y+direction.Y);
            var result=new List<CellPos>{origin};
            for(int length=0;length<=1;length++)for(int width=1;width<=4;width++)
                result.Add(new CellPos(access.X+direction.X*length+side.X*width,access.Y+direction.Y*length+side.Y*width));
            return result;
        }
        public static bool Apron(CellPos origin,int rotation,CellPos point)
        {
            var outward=Outward(rotation);var side=Side(rotation);
            int x=point.X-origin.X-outward.X,y=point.Y-origin.Y-outward.Y;
            int across=x*side.X+y*side.Y;
            return x*outward.X+y*outward.Y==0 && across>=1 && across<=4;
        }
    }
}
