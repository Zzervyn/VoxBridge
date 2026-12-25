using System;
using System.Windows;
using System.Windows.Media;
using System.Collections.Generic;
using System.Linq;

namespace VoxBridge
{
    internal static class Artwork
    {
        internal static Color ColorOf(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        internal static SolidColorBrush Ink(string hex)
        {
            var b=new SolidColorBrush(ColorOf(hex)); b.Freeze(); return b;
        }

        static StreamGeometry Path(IList<Point> pts,bool fill)
        {
            var geom=new StreamGeometry();
            using(var g=geom.Open())
            {
                g.BeginFigure(pts[0],fill,fill);
                for(int i=1;i<pts.Count;i++) g.LineTo(pts[i],true,true);
            }
            geom.Freeze(); return geom;
        }

        static DrawingImage Finish(DrawingGroup group)
        {
            var result=new DrawingImage(group);
            result.Freeze();
            return result;
        }

        static LinearGradientBrush WaveColor(bool bright,double opacity)
        {
            var b=new LinearGradientBrush{StartPoint=new Point(0,.5),EndPoint=new Point(1,.5),Opacity=opacity};
            b.GradientStops.Add(new GradientStop(ColorOf("#007766FF"),0));
            b.GradientStops.Add(new GradientStop(ColorOf(bright?"#A66A3FE6":"#A68B68FF"),.23));
            b.GradientStops.Add(new GradientStop(ColorOf(bright?"#DD7853E5":"#DDB696FF"),.48));
            b.GradientStops.Add(new GradientStop(ColorOf(bright?"#FA6949CE":"#F8DFD4FF"),.59));
            b.GradientStops.Add(new GradientStop(ColorOf(bright?"#F51593C0":"#FC8ED8FF"),.76));
            b.GradientStops.Add(new GradientStop(ColorOf("#0049CABF"),1));
            return b;
        }

        internal static DrawingImage Waveform(bool bright)
        {
            var group=new DrawingGroup();
            using(var dc=group.Open())
            {
                var bounds=new Rect(0,0,480,220);
                dc.DrawRectangle(Brushes.Transparent,null,bounds);
                dc.PushClip(new RectangleGeometry(bounds,18,18));
                var glow=new RadialGradientBrush(ColorOf(bright?"#245938ED":"#555938ED"),ColorOf("#00432EFF"));
                dc.DrawEllipse(glow,null,new Point(260,112),233,140);
                var light=new RadialGradientBrush(ColorOf(bright?"#2234B8CA":"#3545BECF"),ColorOf("#001F619B"));
                dc.DrawEllipse(light,null,new Point(367,118),125,97);
                var dots=Ink(bright?"#386857A4":"#44D8C6FF");
                for(int x=61;x<480;x+=14)
                for(int y=12;y<220;y+=14)
                {
                    if(x<100 && (y<45||y>175)) continue;
                    dc.DrawEllipse(dots,null,new Point(x,y),.72,.72);
                }
                var rnd=new Random(51);
                var fleck=Ink(bright?"#8A8067CC":"#91BEBBFA");
                for(int n=0;n<54;n++)
                {
                    var r=.25+.87*rnd.NextDouble();
                    dc.DrawEllipse(fleck,null,new Point(72+rnd.NextDouble()*396,20+rnd.NextDouble()*180),r,r);
                }

                for(int j=0;j<=32;j++)
                {
                    double p=j/32.0;
                    var pts=new List<Point>(241);
                    for(int i=0;i<=480;i+=2)
                    {
                        double u=i-268;
                        double a=78*Math.Exp(-u*u/12700) + 10*Math.Exp(-(u+152)*(u+152)/3200);
                        double y=111 + Math.Sin((i+50*p)/40)*7
                            + a*(.82*Math.Sin(u*.047 + 3.2*p + .42)+.22*Math.Cos(u*.076-2*p))*(.8+.28*p)
                            + (p-.5)*18*Math.Sin(i*.026);
                        pts.Add(new Point(i,y));
                    }
                    var line=Path(pts,false);
                    if(j%8==0) dc.DrawGeometry(null,new Pen(WaveColor(bright,.075),6),line);
                    dc.DrawGeometry(null,new Pen(WaveColor(bright,j%8==0?.93:.25+.13*Math.Sin(j)),j%8==0?1.58:.75),line);
                }
                for(int j=0;j<=16;j++)
                {
                    double p=j/16.0;
                    var pts=new List<Point>();
                    for(int i=0;i<=480;i+=2)
                    {
                        double u=i-274;
                        double y=110 + (37*Math.Exp(-u*u/24500)+6)*Math.Cos(i*.03+2*p-2.8)
                            +(p-.5)*16*Math.Sin(i*.04);
                        pts.Add(new Point(i,y));
                    }
                    dc.DrawGeometry(null,new Pen(WaveColor(bright,j==0?.69:.20),j==0?1.25:.75),Path(pts,false));
                }
                dc.Pop();
            }
            return Finish(group);
        }

        internal static DrawingImage Plot(IList<double> data, double w,double h,bool bright,out double top)
        {
            w=Math.Max(120,w); h=Math.Max(47,h);
            double max=data.Count==0?0:Math.Max(0,data.Max());
            double step=max>100?50:max>30?10:max>5?5:1;
            top=Math.Max(2,Math.Ceiling(1.13*max/step)*step);
            if(top%2==1) top+=1;
            var group=new DrawingGroup();
            using(var dc=group.Open())
            {
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(-5,-5,w+10,h+10));
                var grid=new Pen(Ink(bright?"#DCE0EF":"#323647"),1){DashStyle=new DashStyle(new double[]{4,5},0)};
                for(int n=0;n<5;n++) dc.DrawLine(grid,new Point(0,h*n/4),new Point(w,h*n/4));
                int slots=Math.Max(10,data.Count-1);
                var line=new List<Point>();
                var edge=Ink(bright?"#6849D6":"#B89BFF");
                var bad=Ink(bright?"#BE3555":"#FC8997");
                for(int n=0;n<data.Count;n++)
                {
                    double x=w*(1-(data.Count-1-n)/(double)slots);
                    var pt=new Point(x,data[n]<0?h:h*(1-data[n]/top));
                    if(data[n]>=0) line.Add(pt);
                    if(data[n]<0 || n==data.Count-1)
                    {
                        if(line.Count>1)
                        {
                            var area=new List<Point>(line);
                            area.Add(new Point(line.Last().X,h)); area.Add(new Point(line[0].X,h));
                            dc.DrawGeometry(new LinearGradientBrush(ColorOf(bright?"#458462F2":"#698E6CF0"),ColorOf("#00846DE6"),90),null,Path(area,true));
                            dc.DrawGeometry(null,new Pen(edge,2.1){LineJoin=PenLineJoin.Round},Path(line,false));
                        }
                        else if(line.Count==1) dc.DrawEllipse(edge,null,line[0],2.5,2.5);
                        line.Clear();
                        if(data[n]<0) dc.DrawEllipse(bad,null,pt,2.8,2.8);
                        else
                        {
                            dc.DrawEllipse(Ink(bright?"#387257EC":"#4FB88AFF"),null,pt,5.5,5.5);
                            dc.DrawEllipse(edge,new Pen(Ink(bright?"#FFFFFF":"#E7DDFF"),1),pt,3,3);
                        }
                    }
                }
            }
            return Finish(group);
        }
    }
}
