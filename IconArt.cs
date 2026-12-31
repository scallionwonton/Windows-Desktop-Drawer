using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
class Art{
static Graphics g;
static void Box(int x,int y,int w,int h,int r,string a,string b){
var p=new GraphicsPath();int d=r*2;
p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();
using(var brush=new LinearGradientBrush(new Rectangle(x,y,w,h),ColorTranslator.FromHtml("#"+a),ColorTranslator.FromHtml("#"+b),75f))g.FillPath(brush,p);}
static void Main(){
int[] sizes={16,20,24,32,40,48,64,96,128,256};
using(var w=new BinaryWriter(File.Create("Drawer.ico"))){
w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);
int offset=6+16*sizes.Length,index=6;
foreach(int n in sizes){
var bmp=new Bitmap(n*4,n*4);g=Graphics.FromImage(bmp);g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(n/64f,n/64f);
Box(23,40,210,193,36,"4597FA","162D88");
Box(31,49,194,142,27,"172869","2668CC");
Box(51,20,151,142,19,"96FAF7","18ACDC");
Box(42,56,172,125,18,"FFFFFF","BEDFFF");
Box(62,76,86,10,5,"7BBCFF","72A3FA");
Box(12,104,232,134,34,"80ECFF","2541CE");
Box(13,109,230,124,33,"3EBEFF","3843EE");
Box(78,144,100,29,14,"1358C5","3439B4");
Box(80,140,96,22,11,"FFFFFF","C6EBFF");
g.Dispose();var result=new Bitmap(n,n);using(var t=Graphics.FromImage(result)){t.InterpolationMode=InterpolationMode.HighQualityBicubic;t.PixelOffsetMode=PixelOffsetMode.Half;t.DrawImage(bmp,0,0,n,n);}
var mem=new MemoryStream();result.Save(mem,System.Drawing.Imaging.ImageFormat.Png);if(n==128)File.WriteAllBytes("preview.png",mem.ToArray());
w.BaseStream.Position=index;w.Write((byte)n);w.Write((byte)n);w.Write((short)0);w.Write((short)1);w.Write((short)32);w.Write((int)mem.Length);w.Write(offset);index+=16;w.BaseStream.Position=offset;w.Write(mem.ToArray());offset+=(int)mem.Length;
}}}}
