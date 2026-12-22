using System;
using System.Windows.Forms;
using System.Reflection;
using System.IO;
using System.Drawing;
using DoiSach.App;
class Check {
 static MainForm f;
 static object Get(string n){return typeof(MainForm).GetField(n,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(f);}
 static void Shot(string n){using(var b=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(b,new Rectangle(Point.Empty,f.Size));b.Save(n+".png");}}
 [STAThread] static void Main(){
 Application.EnableVisualStyles();
 typeof(MainForm).Assembly.GetType("DoiSach.App.Program").GetProperty("DataDir").SetValue(null,Path.GetFullPath("data"),null);
 f=new MainForm(new string[0]);
 f.StartPosition=FormStartPosition.Manual;f.Location=new Point(-3500,0);f.ShowInTaskbar=false;
 f.Size=new Size(1240,760);
 f.Shown+=async delegate{
 try{
 Shot("start");Console.WriteLine("start");
 var settings=Get("_settings");settings.GetType().GetField("Enabled").SetValue(settings,false);
 typeof(MainForm).GetMethod("SetFile",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(f,new object[]{Path.GetFullPath(@"..\..\Source-Multi-UI\DoiSach.Tests\mapping.pptx")});
 ((Button)Get("_start")).PerformClick();
 while((bool)Get("_busy"))await System.Threading.Tasks.Task.Delay(100);
 Console.WriteLine("normalized");if(Get("_res")==null)throw new Exception("No result");
 var tabs=(ListBox)Get("_tabs");
 for(int i=0;i<7;i++){tabs.SelectedIndex=i;Console.WriteLine(((Label)Get("_bigCap")).Text);}
 tabs.SelectedIndex=2;
 Console.WriteLine(((Label)Get("_bigNote")).Text);
 Shot("edit");
 f.Size=new Size(960,600);Shot("small");
 if(((ToolStripButton)Get("_bSet")).IsOnOverflow)throw new Exception("Toolbar overflow");
 var editors=(FlowLayoutPanel)Get("_editors");
 foreach(Control c in editors.Controls) if(c is TextBox){c.Text+=" QA";break;}
 ((Button)Get("_bApply")).PerformClick();
 while((bool)Get("_busy"))await System.Threading.Tasks.Task.Delay(100);
 bool edited=false;foreach(Control c in editors.Controls) if(c is TextBox && c.Text.Contains(" QA"))edited=true;
 if(!edited)throw new Exception("Edit lost");
 Console.WriteLine("Edit verified");
 Console.WriteLine(((Label)Get("_filePreview")).Text);
 if(!((ToolStripButton)Get("_bSave")).Enabled)throw new Exception("Save disabled");
 if(((PictureBox)Get("_big")).Image==null)throw new Exception("Preview missing");
 typeof(MainForm).GetMethod("SetFile",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(f,new object[]{Path.GetFullPath(@"..\..\Source-Multi-UI\DoiSach.Tests\mapping.pptx")});
 Shot("reopen");
 if(!((Button)Get("_start")).Visible)throw new Exception("Cannot reopen");
 typeof(MainForm).GetField("_previewOff",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(f,true);
 ((Button)Get("_start")).PerformClick();
 while((bool)Get("_busy"))await System.Threading.Tasks.Task.Delay(100);
 if(Get("_res")==null)throw new Exception("Reopen failed");
 tabs.SelectedIndex=2;
 Console.WriteLine("Reopen without preview verified");
 }catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}
 f.Close();
 };
 Application.Run(f);
 }
}
