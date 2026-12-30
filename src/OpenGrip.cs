using System.Windows.Automation;
using System;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
[assembly:System.Reflection.AssemblyTitle("OpenGrip")]
[assembly:System.Reflection.AssemblyProduct("OpenGrip")]
[assembly:System.Reflection.AssemblyVersion("1.3.0.0")]
class OpenGrip:Form {
 [StructLayout(LayoutKind.Sequential)] struct Device {public ushort page,usage;public uint flags;public IntPtr hwnd;}
 [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(Device[] d,uint count,uint size);
 [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h,uint cmd,IntPtr data,ref uint size,uint header);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint GetRawInputDeviceInfo(IntPtr h,uint cmd,StringBuilder name,ref uint size);
 [DllImport("user32.dll")] static extern void keybd_event(byte k,byte scan,uint flags,UIntPtr extra);
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 NotifyIcon tray=new NotifyIcon();
 System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
 IntPtr held=IntPtr.Zero;
 DateTime since;
 bool paused;
 string ready{get{return "触摸板 "+(secondPad?"四向手势":"移动指针")+"  ·  滚轮 "+(secondWheel?"普通滚动":"智能识别");}}

 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr w);
 [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr w,int mode);
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
 [DllImport("winmm.dll",CharSet=CharSet.Unicode)] static extern int mciSendString(string command,StringBuilder result,int size,IntPtr hwnd);
 static int Audio(string command){return mciSendString(command,null,0,IntPtr.Zero);}
 static string[] apps={"Codex","Claude"};
 static string Signal(int i){return @"Local\VoiceKeyDone_303A_"+apps[i]+(Path.GetFileName(Application.ExecutablePath)=="Verify.exe"?"_verify":"");}
 EventWaitHandle[] events=new EventWaitHandle[2];
 System.Collections.Generic.List<string> history=new System.Collections.Generic.List<string>();
 IntPtr[] focus=new IntPtr[5];
 bool ctrl,local,recording,busy;
 EventWaitHandle[] diag=new EventWaitHandle[13];
 string last="尚未检测到设备按键";
 string Ready(){return "OpenGrip · "+(paused?"已暂停":local?modelNames[modelIndex]+" · 长按语音键录音":ready);}
 void Tip(string t){tray.ShowBalloonTip(2500,"OpenGrip",t,ToolTipIcon.Info);}
 void Board(){MessageBox.Show(history.Count==0?"本次启动后暂无完成提醒":string.Join(Environment.NewLine,history.ToArray()),"OpenGrip · 最近完成 · 仅本机内存");}
 void Release(){
  CancelScroll();
  StopSelect();
  if(ctrl){keybd_event(91,91,3,UIntPtr.Zero);keybd_event(162,29,2,UIntPtr.Zero);ctrl=false;diag[9].Set();}
  if(recording){Audio("close vkrec");recording=false;}
  held=IntPtr.Zero;tray.Text=Ready();
 }
 static string LocalPath(string key,string leaf){
  string value=Environment.GetEnvironmentVariable(key);
  if(!String.IsNullOrEmpty(value)&&System.Text.RegularExpressions.Regex.IsMatch(value,@"^[A-Za-z]:[\\/]"))return value;
  return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OpenGrip",leaf);
 }
 static readonly string pythonExe=LocalPath("OWP_PYTHON","python.exe");
 static readonly string hubDir=LocalPath("OWP_VOICE_HUB","voice-hub");
 static readonly string[] modelIds={"sensevoice","cohere2"};
 static readonly string[] modelNames={"SenseVoice Small","Cohere Transcribe 2.0 Q8"};
 static readonly string[][] languages={new[]{"auto","zh","en","yue","ja","ko"},new[]{"auto","zh","en","ja","ko","ar","nl","fr","de","el","it","pl","pt","es","vi"}};
 static readonly string[][] languageNames={"自动检测 普通话 英语 粤语 日语 韩语".Split(' '),"自动检测 普通话 英语 日语 韩语 阿拉伯语 荷兰语 法语 德语 希腊语 意大利语 波兰语 葡萄牙语 西班牙语 越南语".Split(' ')};
 int modelIndex=0;string language="auto";bool copyResult;
 StepCombo sourceBox,modelBox,languageBox,resultBox;Label audioStatus,audioHint;ToolStripMenuItem offline;
 static bool ModelReady(int index){
  try{
   if(!File.Exists(pythonExe)||!File.Exists(Path.Combine(hubDir,"hub.py")))return false;
   var js=new System.Web.Script.Serialization.JavaScriptSerializer();
   dynamic all=js.DeserializeObject(File.ReadAllText(Path.Combine(hubDir,"config.json")));
   var cfg=all["models"][modelIds[index]];
   if(!File.Exists((string)cfg["python"]))return false;
   string root=cfg["model"];
   if(index==1)return File.Exists(root)&&File.Exists((string)cfg["server"])&&File.Exists(Path.Combine(hubDir,"cohere_worker.py"));
   return File.Exists(Path.Combine(root,"model.pt"))&&File.Exists(Path.Combine(root,"config.yaml"))&&File.Exists(Path.Combine(hubDir,"worker.py"));
  }catch{return false;}
 }
 static string Request(int idx,string lang){
  if(Array.IndexOf(languages[idx],lang)<0)throw new ArgumentException("识别语言无效");
  return "{\"model\":\""+modelIds[idx]+"\",\"mode\":\"transcribe\",\"language\":\""+lang+"\",\"source_audio\":\"voice.wav\",\"output\":\"out.txt\"}";
 }
 void SyncAudio(){
  if(offline!=null){offline.Text="使用本机识别 · "+modelNames[modelIndex];offline.Checked=local;}
  if(!ctrl&&!recording)tray.Text=Ready();
 }
 void AudioInfo(){
  int i=modelBox.SelectedIndex;if(i<0)return;
  bool ok=ModelReady(i);
  audioStatus.Text=(ok?"模型文件齐全":"缺少本机文件")+"   ·   "+(i==0?"CPU":"Vulkan")+"   ·   "+(languages[i].Length-1)+" 种语言";
  audioStatus.ForeColor=ok?teal:Color.DarkRed;
  audioHint.Text=sourceBox.SelectedIndex==1?"本机使用系统默认麦克风。松开后转写，最多录制 120 秒。":"当前选择微信。下方参数仅在切换到本机识别后生效。";
 }
 StepCombo AudioField(string title,int y,string[] options){
  Lab(title,414,y-2,126,30,10,true,ink);
  var b=Choice(title,558,y,372,false,false);b.Items.Clear();b.Items.AddRange(options);return b;
 }
 void AudioSelection(bool enabled,int idx,string lang,bool copy){
  sourceBox.SelectedIndex=enabled?1:0;modelBox.SelectedIndex=idx;
  languageBox.SelectedIndex=Math.Max(0,Array.IndexOf(languages[idx],lang));
  resultBox.SelectedIndex=copy?1:0;AudioInfo();
 }
 class Found {
  public string name,path,state;public int id;
  public Found(string n,string p,string s,int i){name=n;path=p;state=s;id=i;}
 }
 static System.Collections.Generic.List<Found> Inventory(){
  var rows=new System.Collections.Generic.List<Found>();
  var seen=new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
  for(int i=0;i<modelNames.Length;i++){
   string file=Path.Combine(hubDir,"config.json");
   try{dynamic hub=new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(File.ReadAllText(file));file=(string)hub["models"][modelIds[i]]["model"];}catch{}
   bool ready=ModelReady(i);rows.Add(new Found(modelNames[i],file,ready?"已接入 · 文件齐全":"已接入 · 文件缺失",ready?i:-1));seen.Add(Path.GetFullPath(file));
  }
  string cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".cache");
  string hf=Environment.GetEnvironmentVariable("HF_HOME");
  if(String.IsNullOrWhiteSpace(hf))hf=Path.Combine(cache,"huggingface");
  var roots=new[]{Path.Combine(hf,"hub"),Path.Combine(cache,"huggingface","hub"),Environment.GetEnvironmentVariable("HF_HUB_CACHE"),Path.Combine(cache,"modelscope","models"),Environment.GetEnvironmentVariable("MODELSCOPE_CACHE"),Path.Combine(cache,"whisper")};
  foreach(string root in roots){
   if(string.IsNullOrWhiteSpace(root)||root.StartsWith(@"\\")||!Directory.Exists(root))continue;
   try{
    var todo=new System.Collections.Generic.Queue<Tuple<string,int>>();
    todo.Enqueue(Tuple.Create(root,0));int remaining=1600;
    while(todo.Count>0&&remaining-->0){
     var item=todo.Dequeue();var dir=new DirectoryInfo(item.Item1);
     if(!seen.Add(dir.FullName))continue;
     try{
      if(item.Item2!=0&&(dir.Attributes&FileAttributes.ReparsePoint)!=0)continue;
      if(item.Item2<5)foreach(var sub in dir.EnumerateDirectories()){
       if(sub.Name.StartsWith(".")||sub.Name=="blobs"||sub.Name=="refs"||sub.Name=="datasets")continue;
       if(item.Item2==0&&sub.Name.StartsWith("models--")&&!System.Text.RegularExpressions.Regex.IsMatch(sub.Name,"whisper|transcribe|sensevoice|asr|paraformer|wav2vec|speech-to-text",System.Text.RegularExpressions.RegexOptions.IgnoreCase))continue;
       todo.Enqueue(Tuple.Create(sub.FullName,item.Item2+1));
      }
      if(!System.Text.RegularExpressions.Regex.IsMatch(dir.FullName,"whisper|transcribe|sensevoice|asr|paraformer|wav2vec|speech-to-text",System.Text.RegularExpressions.RegexOptions.IgnoreCase))continue;
      foreach(FileInfo f in dir.EnumerateFiles()){
       if(!System.Text.RegularExpressions.Regex.IsMatch(f.Name,@"\.(pt|bin|safetensors|onnx|gguf)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase))continue;
       if(f.Length<1024*1024||!seen.Add(f.FullName))continue;
       string n=dir.Name=="whisper"?"Whisper "+Path.GetFileNameWithoutExtension(f.Name):dir.Parent!=null&&dir.Parent.Name=="snapshots"?dir.Parent.Parent.Name.Replace("models--","").Replace("--"," / "):dir.Name;
       string state="仅缓存 · 未接入";
       if(f.Name=="large-v3-turbo.pt"&&f.Length<1000000000)state="疑似未下载完整";
       rows.Add(new Found(n,f.FullName,state,-1));
       if(dir.Name!="whisper")break;
      }
     }catch(UnauthorizedAccessException){}catch(IOException){}
    }
   }catch(Exception){}
  }
  return rows;
 }
 void ShowScan(System.Collections.Generic.List<Found> rows){
  using(var f=new Form{Text="OpenGrip  ·  本机语音识别模型",StartPosition=FormStartPosition.CenterParent,Icon=Icon,BackColor=surface,ForeColor=ink,MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog}){
   float z=((SharpForm)panel).zoom;f.Font=UiFont(10,false,z);f.ClientSize=new Size(Px(740,z),Px(425,z));
   var list=new ListView{View=View.Details,MultiSelect=false,FullRowSelect=true,HideSelection=false,HeaderStyle=ColumnHeaderStyle.Nonclickable,Bounds=Physical(new Rectangle(22,58,696,224),z),BorderStyle=BorderStyle.FixedSingle};
   list.Columns.Add("语音识别模型",Px(420,z));list.Columns.Add("本机状态",Px(240,z));
   int ok=0;
   foreach(var row in rows){
    var l=new ListViewItem(new string[]{row.name,row.state});l.ForeColor=row.id>=0?teal:muted;list.Items.Add(l);if(row.id>=0)ok++;
   }
   var label=new Label{Text="发现 "+rows.Count+" 项，"+ok+" 项已接入且文件齐全。仅检查文件，未加载模型。",ForeColor=ink,Bounds=Physical(new Rectangle(22,19,700,32),z)};
   var path=new TextBox{ReadOnly=true,Multiline=true,BorderStyle=BorderStyle.None,BackColor=mist,ForeColor=ink,Bounds=Physical(new Rectangle(22,294,696,58),z)};
   var use=new Button{Text="选用此模型",Enabled=false,Bounds=Physical(new Rectangle(572,367,146,37),z)};
   var close=new Button{Text="关闭",DialogResult=DialogResult.Cancel,Bounds=Physical(new Rectangle(456,367,100,37),z)};
   var desc=new Label{Text="扫描范围为 Voice Hub 及本机常用语音模型缓存",ForeColor=muted,Bounds=Physical(new Rectangle(22,375,430,30),z)};
   list.SelectedIndexChanged+=delegate{
    use.Enabled=false;if(list.SelectedIndices.Count!=1)return;
    Found row=rows[list.SelectedIndices[0]];path.Text=row.path;use.Enabled=row.id>=0;
   };
   use.Click+=delegate{
    if(list.SelectedIndices.Count!=1)return;int i=rows[list.SelectedIndices[0]].id;
    if(i>=0&&ModelReady(i)){sourceBox.SelectedIndex=1;modelBox.SelectedIndex=i;AudioInfo();f.Close();}
   };
   list.DoubleClick+=delegate{if(use.Enabled)use.PerformClick();};
   f.Controls.AddRange(new Control[]{label,list,path,desc,use,close});f.CancelButton=close;
   f.Shown+=delegate{foreach(ListViewItem l in list.Items)if(rows[l.Index].id==modelBox.SelectedIndex){l.Selected=true;l.Focused=true;break;}};
   f.ShowDialog(panel);
  }
 }

 void BuildAudio(){
  sourceBox=AudioField("语音输入方式",161,new[]{"微信语音    Ctrl + Win","本机语音识别"});
  audioHint=Lab("",414,194,526,29,9.5f,false,muted);
  modelBox=AudioField("本机识别模型",242,modelNames);
  languageBox=AudioField("识别语言",286,new string[0]);
  resultBox=AudioField("转写结果",330,new[]{"打开预览窗口","复制到剪贴板（覆盖原内容）"});
  audioStatus=Lab("",414,377,350,34,10,true,accent);
  var scan=Make("扫描本机模型",772,375,158,false);
  scan.Click+=delegate{
   scan.Enabled=false;scan.Text="扫描中…";
   ThreadPool.QueueUserWorkItem(delegate{
    System.Collections.Generic.List<Found> rows=null;
    try{rows=Inventory();}catch{}
    try{BeginInvoke((Action)delegate{
     if(scan.IsDisposed||panel==null)return;
     scan.Enabled=true;scan.Text="扫描本机模型";AudioInfo();
     if(rows!=null)ShowScan(rows);else MessageBox.Show(panel,"无法读取本机缓存。");
    });}catch{}
   });
  };
  Lab("扫描只检查本机文件，不下载或加载模型。Voice Hub 可能保留转写记录。",414,415,526,29,9.5f,false,muted);
  Lab("开源模型",414,460,118,30,10,true,ink);
  var catalog=Choice("Hugging Face 语音识别模型",520,460,264,false,false);
  string[] names={"Qwen3-ASR 0.6B","Qwen3-ASR 1.7B","Fun-ASR Nano 2512","Whisper Small","Whisper Large v3 Turbo"};
  string[] repos={"Qwen/Qwen3-ASR-0.6B","Qwen/Qwen3-ASR-1.7B","FunAudioLLM/Fun-ASR-Nano-2512","openai/whisper-small","openai/whisper-large-v3-turbo"};
  catalog.Items.Clear();catalog.Items.AddRange(names);catalog.SelectedIndex=0;
  Action<string> visit=delegate(string url){try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch{MessageBox.Show(url,"Hugging Face");}};
  Make("模型主页 ↗",796,455,134,false).Click+=delegate{visit("https://huggingface.co/"+repos[catalog.SelectedIndex]);};
  Lab("仅供浏览和下载，不会自动安装或接入。",414,504,343,32,9.5f,false,muted);
  Make("全部语音识别模型 ↗",746,502,184,false).Click+=delegate{visit("https://huggingface.co/models?pipeline_tag=automatic-speech-recognition");};
  int previous=0;
  modelBox.SelectedIndexChanged+=delegate{
   int i=modelBox.SelectedIndex;if(i<0)return;
   string old=languageBox.SelectedIndex<0?"auto":languages[previous][languageBox.SelectedIndex];
   languageBox.Items.Clear();languageBox.Items.AddRange(languageNames[i]);
   languageBox.SelectedIndex=Math.Max(0,Array.IndexOf(languages[i],old));previous=i;AudioInfo();
  };
  sourceBox.SelectedIndexChanged+=delegate{AudioInfo();};
  AudioSelection(local,modelIndex,language,copyResult);
 }

 void Transcribe(){
  recording=false;Audio("stop vkrec");
  string dir=Path.Combine(Path.GetTempPath(),"OpenGrip"+Guid.NewGuid().ToString("N"));
  string wav=Path.Combine(dir,"voice.wav"),txt=Path.Combine(dir,"out.txt"),req=Path.Combine(dir,"req.json");
  try{
   Directory.CreateDirectory(dir);
   if(Audio("save vkrec \""+wav+"\"")!=0){Alert(5);Tip("录音保存失败");return;}
  }catch{Alert(5);Tip("临时目录不可用");return;}finally{Audio("close vkrec");}
  int useModel=modelIndex;string lang=language;bool copy=copyResult;busy=true;Tip(modelNames[useModel]+" 正在本地转写");
  ThreadPool.QueueUserWorkItem(delegate{
   string result=null;
   try{
    File.WriteAllText(req,Request(useModel,lang));
    var a=new ProcessStartInfo(pythonExe,"\""+Path.Combine(hubDir,"hub.py")+"\" run --request \""+req+"\" --project \""+dir+"\"");
    a.EnvironmentVariables["PYTHONUTF8"]="1";
    a.CreateNoWindow=true;a.UseShellExecute=false;a.WorkingDirectory=dir;
    a.EnvironmentVariables["HF_HUB_OFFLINE"]="1";a.EnvironmentVariables["TRANSFORMERS_OFFLINE"]="1";
    using(var proc=Process.Start(a)){proc.WaitForExit();if(proc.ExitCode==0)result=File.ReadAllText(txt);}
   }catch{}finally{try{File.Delete(wav);File.Delete(txt);File.Delete(req);Directory.Delete(dir);}catch{}}
   try{BeginInvoke((Action)delegate{
    busy=false;Alert(string.IsNullOrWhiteSpace(result)?5:4);
    if(string.IsNullOrWhiteSpace(result)){Tip("本地转写未返回文字，请检查默认麦克风及 Voice Hub");return;}
    if(copy)try{Clipboard.SetText(result.Trim());Tip("转写已复制");return;}catch{Tip("剪贴板不可用，改为预览");}
    var f=new Form{Text="本机转写 · 选中文字后 Ctrl+C 复制"};float scale=GetDpiForWindow(f.Handle)/96f;f.Size=new Size(Px(540,scale),Px(280,scale));
    var box=new TextBox{Multiline=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,Text=result};
    f.Controls.Add(box);f.Show();box.SelectAll();
   });}catch{}
  });
 }
 bool Vendor(){return Process.GetProcessesByName("WhisPrompt").Length>0;}
 void Voice(){
  if(local){
   if(busy){Tip("上一段还在识别");return;}
   if(!ModelReady(modelIndex)){Alert(5);Tip("本机模型文件缺失，请检查音频模型设置");return;}
   if(Audio("open new type waveaudio alias vkrec")!=0||Audio("record vkrec")!=0){Audio("close vkrec");Alert(5);Tip("无法开启默认录音设备");return;}
   recording=true;tray.Text="OpenGrip · 正在本机录音 · 松开按键 结束";return;
  }
  if(Process.GetProcessesByName("Weixin").Length==0){Tip("请启动微信或右键切换至本机识别");return;}
  if(GetAsyncKeyState(17)<0||GetAsyncKeyState(91)<0||GetAsyncKeyState(92)<0)return;
  keybd_event(162,29,0,UIntPtr.Zero);keybd_event(91,91,1,UIntPtr.Zero);ctrl=true;diag[8].Set();tray.Text="OpenGrip · 微信 · Ctrl + Win";
 }
 static readonly string[] actions="None Paste Copy Enter ShiftEnter Backspace Undo Redo Codex Maximize Windows Board Escape Tab Space Left Right SelectAll Cut Find Save Home End Up Down Delete NewTab CloseTab SwitchTab Screenshot TogglePad ToggleWheel ScrollUp ScrollDown CaretLeft CaretRight SelectLeft SelectRight".Split(' ');
 static readonly string[] captions="未分配 粘贴 复制 回车／发送 换行（Shift+Enter） 退格 撤销 重做 打开_Codex 最大化／还原 任务视图 完成记录 退出_Esc 制表_Tab 空格 向左 向右 全选 剪切 查找 保存 行首 行尾 向上 向下 删除 新建标签 关闭标签 下一标签 截图 切换触摸板模式 切换滚轮模式 向上滚动 向下滚动 光标左移 光标右移 向左选字 向右选字".Replace("_","·").Split(' ');
 static string[] Defaults(){return new string[]{
  "Enter","Paste","None","Voice",
  "Space","Backspace","None","HoldSelect",
  "TogglePad","ToggleWheel","Copy","Tab",
  "Windows","None","None","Board",
  "None","None","None","None","ScrollDown","ScrollUp","CaretLeft","CaretRight"};}
 static readonly string[] slots={"A","B","C","Wheel"}, gestures={"single","double","triple","hold"};
 string[] bindings=Defaults();
 int speed=100,interval=620;
 string config=Path.Combine(Application.StartupPath,"keys.txt");
 static string Slot(int i){if(i>=16)return padNames[i-16];return slots[i/4]+"."+(i/4==3&&i%4==0?"click":gestures[i%4]);}
 void ReadConfig(){
  bool useLocal=false,copy=false;int idx=0;string lang="auto";
  var values=Defaults();int v=100,t=620,d=220,h=100,r=100;bool only=false,fine=true;int policy=1,inertia=2;
  foreach(string line in File.Exists(config)?File.ReadAllLines(config):new string[0]){
   if(line.Trim().Length==0)continue;
   var p=line.Split('=');if(p.Length!=2)throw new FormatException();
   string a=p[1].Trim();
   if(p[0]=="AudioLocal"){useLocal=bool.Parse(a);continue;}
   if(p[0]=="AudioModel"){idx=Array.IndexOf(modelIds,a);continue;}
   if(p[0]=="AudioLanguage"){lang=a;continue;}
   if(p[0]=="AudioCopy"){copy=bool.Parse(a);continue;}
   if(p[0]=="Touchpad"){v=int.Parse(a);continue;}
   if(p[0]=="Interval"){t=int.Parse(a);continue;}
   if(p[0]=="CaretRate"){h=int.Parse(a);continue;}
   if(p[0]=="ScrollRate"){r=int.Parse(a);continue;}
   if(p[0]=="Inertia"){inertia=int.Parse(a);if(inertia<0||inertia>3)throw new FormatException();continue;}
   if(p[0]=="SmoothPad"){fine=bool.Parse(a);continue;}
   if(p[0]=="CaretPolicy"){policy=int.Parse(a);if(policy<0||policy>2)throw new FormatException();continue;}
   if(p[0]=="PadDistance"){d=int.Parse(a);continue;}
   if(p[0]=="PadPressed"){only=bool.Parse(a);continue;}
   int i=0;while(i<24&&Slot(i)!=p[0])i++;
   if(i==24||!(Array.IndexOf(actions,a)>=0||(i<16&&i%4==3&&(a=="Voice"||a=="HoldSelect"))))throw new FormatException();
   values[i]=a;
  }
  if(v<50||v>200||t<500||t>900)throw new FormatException();
  if(h<25||h>250||r<25||r>250||d<60||d>800)throw new FormatException();
  if(idx<0||Array.IndexOf(languages[idx],lang)<0)throw new FormatException();
  local=useLocal;modelIndex=idx;language=lang;copyResult=copy;SyncAudio();
  bindings=values;speed=v;interval=t;distance=d;inertiaLevel=inertia;smoothPad=fine;caretPolicy=policy;caretRate=h;scrollRate=r;pressOnly=only;StopSelect();ResetPad();
 }
 void LoadBindings(){try{ReadConfig();}catch{Tip("配置格式错误，沿用当前映射");}}
 void SaveConfig(string[] values,int v,int t){
  var lines=new System.Collections.Generic.List<string>();
  for(int i=0;i<24;i++)lines.Add(Slot(i)+"="+values[i]);
  lines.Add("Touchpad="+v);lines.Add("Interval="+t);
  lines.Add("Inertia="+pendingInertia);
  lines.Add("SmoothPad="+pendingSmooth);lines.Add("CaretPolicy="+pendingPolicy);
  lines.Add("CaretRate="+caretSlider.Value);lines.Add("ScrollRate="+scrollSlider.Value);
  lines.Add("PadDistance="+(int)padDistance.Value);lines.Add("PadPressed="+padMode.Checked);
  if(recording||ctrl)throw new Exception("请先松开语音键。");
  bool enable=sourceBox.SelectedIndex==1;int idx=modelBox.SelectedIndex;
  bool copy=resultBox.SelectedIndex==1;string lang=languages[idx][languageBox.SelectedIndex];
  if(enable&&!ModelReady(idx))throw new Exception("所选模型的文件不完整，请先检查模型。");
  lines.Add("AudioLocal="+enable);lines.Add("AudioModel="+modelIds[idx]);lines.Add("AudioLanguage="+lang);lines.Add("AudioCopy="+copy);
  string temp=config+"."+Guid.NewGuid().ToString("N")+".tmp";
  File.WriteAllLines(temp,lines.ToArray());if(File.Exists(config))File.Replace(temp,config,config+".bak");else File.Move(temp,config);
  local=enable;modelIndex=idx;language=lang;copyResult=copy;SyncAudio();
  bindings=values;speed=v;interval=t;distance=(int)padDistance.Value;inertiaLevel=pendingInertia;smoothPad=pendingSmooth;caretPolicy=pendingPolicy;caretRate=caretSlider.Value;scrollRate=scrollSlider.Value;pressOnly=padMode.Checked;CapturePointer();ClearPending();
 }
 readonly Stopwatch watch=Stopwatch.StartNew();
 long[] until=new long[4];IntPtr[] waitingWindow=new IntPtr[4];
 void ClearPending(){StopSelect();ResetPad();Array.Clear(until,0,4);}
 bool testing;
 string testInfo="等待按键";Label status;
 bool selftest;string observed="";
 void Dispatch(int k,int g){
  string action=bindings[k*4+g];
  if(selftest){if(action=="TogglePad"||action=="ToggleWheel")Execute(k,action);observed+=action+" ";return;}
  if(testing){testInfo=slots[k]+"   "+new[]{"单击","双击","三击","长按"}[g]+"   →   "+(action=="Voice"?"语音输入":action=="HoldSelect"?"按住选中":captions[Array.IndexOf(actions,action)]);return;}
  if(paused||ctrl||recording||focus[k]!=GetForegroundWindow()||Vendor())return;
  Execute(k,action);
 }
 void ClickEvent(int k,int count,IntPtr win,long now){
  if(until[k]!=0){
   bool same=waitingWindow[k]==win;long due=until[k];until[k]=0;
   if(same&&now<=due&&(count==1||count==3)){focus[k]=win;Dispatch(k,2);return;}
   if(same){focus[k]=win;Dispatch(k,1);}
  }
  focus[k]=win;
  if(count==2&&(testing||bindings[k*4+2]!="None")){
   until[k]=now+interval;waitingWindow[k]=win;testInfo=slots[k]+"   双击 · 等待第三下";return;
  }
  Dispatch(k,count-1);
 }
 void Flush(long now){
  for(int k=0;k<4;k++)if(until[k]>0&&now>until[k]){
   until[k]=0;focus[k]=waitingWindow[k];Dispatch(k,1);
  }
 }
 [DllImport("user32.dll")]static extern bool GetPhysicalCursorPos(out Point p);
 [DllImport("user32.dll")]static extern bool SetPhysicalCursorPos(int x,int y);
 IntPtr mouseDev;double fx,fy;int preview=0;
 static int Delta(int raw,int percent,ref double rem){
  double x=raw*(percent-100)/100.0+rem;int correction=(int)Math.Round(x);rem=x-correction;return correction;
 }
 bool IsOurDevice(IntPtr dev){
  if(dev==IntPtr.Zero)return false;
  uint n=512;var name=new StringBuilder(512);
  return GetRawInputDeviceInfo(dev,0x20000007,name,ref n)!=uint.MaxValue&&name.ToString().ToUpperInvariant().Contains("VID_303A&PID_8001&MI_02");
 }
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr w,StringBuilder s,int n);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr w,StringBuilder s,int n);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr w,out int pid);
 IntPtr wheelWindow;int remainder;
 long openingUntil;int earlySteps;
 static bool TaskView(IntPtr w){
  if(w==IntPtr.Zero)return false;
  var s=new StringBuilder(128);
  if(GetClassName(w,s,128)==0||s.ToString()!="XamlExplorerHostIslandWindow")return false;
  if(GetWindowText(w,s,128)==0)return false;
  string title=s.ToString();
  if(title!="任务视图"&&title!="Task View"&&title!="工作檢視"&&title!="工作視圖")return false;
  int pid;GetWindowThreadProcessId(w,out pid);
  try{using(var p=Process.GetProcessById(pid))return p.ProcessName.Equals("explorer",StringComparison.OrdinalIgnoreCase);}catch{return false;}
 }
 void ViewKey(IntPtr w,byte key){
  if(GetForegroundWindow()!=w||!TaskView(w)||paused||testing||ctrl||recording)return;
  byte ext=(byte)(key==37||key==39?1:0);
  keybd_event(key,0,ext,UIntPtr.Zero);keybd_event(key,0,(uint)(ext|2),UIntPtr.Zero);
 }
 void MoveSelection(IntPtr w,int delta){
  if(wheelWindow!=w){wheelWindow=w;remainder=0;}
  remainder+=delta;
  while(Math.Abs(remainder)>=120){
   int sign=Math.Sign(remainder);remainder-=sign*120;
   ViewKey(w,(byte)(sign>0?37:39));
  }
 }
 [StructLayout(LayoutKind.Sequential)] struct ThreadInfo {
  public int cb,flags;
  public IntPtr active,focus,capture,menu,move,caret;
  public int left,top,right,bottom;
 }
 [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref ThreadInfo info);
 [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int WindowStyle(IntPtr w,int index);
 static ThreadInfo CurrentFocus(){
  ThreadInfo i=new ThreadInfo();i.cb=Marshal.SizeOf(i);
  if(!GetGUIThreadInfo(0,ref i))return new ThreadInfo();return i;
 }
 [DllImport("user32.dll")]static extern IntPtr GetParent(IntPtr w);
 [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point pt);
 [DllImport("user32.dll")]static extern bool GetCursorPos(out Point pt);
 [DllImport("user32.dll")]static extern IntPtr SendMessageTimeout(IntPtr w,uint msg,IntPtr wp,IntPtr lp,uint flags,uint timeout,out IntPtr result);
 static string ClassOf(IntPtr w){
  var text=new StringBuilder(160);if(w!=IntPtr.Zero)GetClassName(w,text,160);return text.ToString().ToLowerInvariant();
 }
 static bool ComboClass(string c){return c=="combobox"||c.StartsWith("windowsforms10.combobox.");}
 static IntPtr ComboHandle(IntPtr focus){
  if(ComboClass(ClassOf(focus)))return focus;
  IntPtr parent=GetParent(focus);
  return ComboClass(ClassOf(parent))?parent:IntPtr.Zero;
 }
 static bool HoverCombo(IntPtr box){
  Point pt;if(!GetCursorPos(out pt))return false;
  IntPtr under=WindowFromPoint(pt);return under==box||GetParent(under)==box;
 }
 static bool NativeOpen(IntPtr box){
  IntPtr value;return SendMessageTimeout(box,0x157,IntPtr.Zero,IntPtr.Zero,2,40,out value)!=IntPtr.Zero&&value!=IntPtr.Zero;
 }
 // The settings page sees raw and ordinary wheel messages. Match them in either order.
 class StepCombo:ComboBox{
  int fraction,lastSource,stamp,previous;
  public void Advance(int delta,int source){
   int now=Environment.TickCount;
   if(source!=lastSource&&lastSource!=0&&delta==previous&&unchecked((uint)(now-stamp))<85){
    lastSource=0;return;
   }
   stamp=now;lastSource=source;previous=delta;
   fraction+=delta;
   int steps=fraction/120;fraction%=120;
   if(steps!=0&&Items.Count!=0)SelectedIndex=Math.Max(0,Math.Min(Items.Count-1,SelectedIndex-steps));
  }
  protected override void WndProc(ref Message msg){
   if(msg.Msg==0x20a&&Focused&&!Modified()){
    Advance((short)(msg.WParam.ToInt64()>>16),1);msg.Result=IntPtr.Zero;return;
   }
   base.WndProc(ref msg);
  }
 }
 static bool ComboElement(AutomationElement el){
  var kind=el.Current.ControlType;
  if(kind==ControlType.ComboBox)return true;
  if(kind!=ControlType.ListItem&&kind!=ControlType.Edit&&kind!=ControlType.List)return false;
  for(int i=0;i<4;i++){
   el=TreeWalker.ControlViewWalker.GetParent(el);if(el==null)break;
   var type=el.Current.ControlType;
   if(type==ControlType.ComboBox)return true;
   if(type==ControlType.Window||type==ControlType.Document)break;
  }
  return false;
 }

 static volatile int caretPolicy=1;
 bool smoothPad=true,pendingSmooth;int pendingPolicy;
 static bool IsEditable(ThreadInfo info,out bool combo){return CheckInput(info,out combo,0);}
 static bool CheckInput(ThreadInfo info,out bool combo,int policy){
  combo=false;
  IntPtr box=ComboHandle(info.focus);
  if(box!=IntPtr.Zero){
   if(!NativeOpen(box)&&HoverCombo(box))return false;
   combo=true;return true;
  }
  if(ClassOf(info.focus)=="combolbox"){combo=true;return true;}

  if(info.focus==IntPtr.Zero)return false;
  var s=new StringBuilder(256);GetClassName(info.focus,s,256);
  string c=s.ToString().ToLowerInvariant();
  if(c=="edit"||c.StartsWith("richedit")||c.StartsWith("windowsforms10.edit.")||c.StartsWith("windowsforms10.richedit")){
   return (WindowStyle(info.focus,-16)&(0x800|0x20|0x8000000))==0;
  }
  try{
   var el=AutomationElement.FocusedElement;
   if(el==null||!el.Current.IsEnabled||el.Current.IsPassword||!el.Current.HasKeyboardFocus)return false;
   if(ComboElement(el)){combo=true;return true;}
   var kind=el.Current.ControlType;
   bool opaque=kind==ControlType.Window||kind==ControlType.Pane||kind==ControlType.Group||kind==ControlType.Custom;
   if(!opaque&&kind!=ControlType.Edit&&kind!=ControlType.Document)return false;
   object ro=el.GetCurrentPropertyValue(ValuePattern.IsReadOnlyProperty,true);
   if(ro is bool)return !(bool)ro;
   object pattern;
   if(el.TryGetCurrentPattern(TextPattern.Pattern,out pattern)){
    var sel=((TextPattern)pattern).GetSelection();
    if(sel.Length>0){
     var flag=sel[0].GetAttributeValue(TextPattern.IsReadOnlyAttribute);
     if(flag is bool)return !(bool)flag;
    }
   }
   if(kind==ControlType.Edit||(kind==ControlType.Document&&info.caret!=IntPtr.Zero))return true;
   if(policy==0||!opaque||info.active==IntPtr.Zero||info.menu!=IntPtr.Zero||(info.flags&0x1e)!=0)return false;
   if(c=="progman"||c=="workerw"||c=="shell_traywnd"||c=="#32768"||c=="#32770")return false;
   int pid;GetWindowThreadProcessId(info.focus,out pid);
   if(el.Current.ProcessId!=pid)return false;
   if(policy==2||info.caret!=IntPtr.Zero)return true;
   // A focused native host with no exposed children for the actual editor.
   return el.Current.NativeWindowHandle==info.focus.ToInt64()&&
    (el.Current.FrameworkId=="Win32"||el.Current.FrameworkId=="Qt")&&
    (kind==ControlType.Window||kind==ControlType.Pane||kind==ControlType.Custom);
  }catch{return false;}
 }
 static bool Modified(){
  return GetAsyncKeyState(17)<0||GetAsyncKeyState(18)<0||GetAsyncKeyState(91)<0||GetAsyncKeyState(92)<0;
 }
 bool checkingEdit;int queuedDelta,editRest;IntPtr editTarget,editWin;long lastTurn;int generation;
 void CaretWheel(IntPtr w,int delta){
  ThreadInfo info=CurrentFocus();
  if(info.focus==IntPtr.Zero||info.active!=w||Modified()||held!=IntPtr.Zero)return;
  var own=Control.FromHandle(info.focus) as StepCombo;
  if(own!=null){own.Advance(delta,2);return;}
  long now=watch.ElapsedMilliseconds;
  if(editWin!=w||editTarget!=info.focus||now-lastTurn>800){
   generation++;checkingEdit=false;editRest=queuedDelta=0;editWin=w;editTarget=info.focus;
  }
  lastTurn=now;queuedDelta=Math.Max(-1440,Math.Min(1440,queuedDelta+delta));
  if(checkingEdit)return;
  checkingEdit=true;int id=generation;
  ThreadPool.QueueUserWorkItem(delegate{
   bool combo;bool ok=IsEditable(info,out combo);
   try{BeginInvoke((Action)delegate{
    if(id!=generation)return;
    checkingEdit=false;int dist=queuedDelta;queuedDelta=0;
    if(!ok||watch.ElapsedMilliseconds-lastTurn>400||paused||testing||ctrl||recording||held!=IntPtr.Zero||
       GetForegroundWindow()!=w||CurrentFocus().focus!=info.focus||Modified()||Vendor()){editRest=0;return;}
    editRest+=dist;
    while(Math.Abs(editRest)>=120){
     if(GetForegroundWindow()!=w||CurrentFocus().focus!=info.focus||Modified()){editRest=0;return;}
     int sign=Math.Sign(editRest);editRest-=sign*120;
     byte key=(byte)(combo?(sign>0?38:40):(sign>0?37:39));
     byte scan=(byte)(combo?(sign>0?72:80):(sign>0?75:77));keybd_event(key,scan,1,UIntPtr.Zero);keybd_event(key,scan,3,UIntPtr.Zero);
    }
   });}catch{}
  });
 }


 int selectKey=-1,selectDelta,selectEpoch;
 IntPtr selectDev,selectWin,selectFocus;
 long selectStart;
 bool Selecting{get{return selectKey>=0;}}
 bool MatchSelection(){
  return Selecting&&watch.ElapsedMilliseconds-selectStart<60000&&GetForegroundWindow()==selectWin&&
   CurrentFocus().focus==selectFocus&&!paused&&!testing&&!ctrl&&!recording&&!Modified();
 }
 void StopSelect(){
  if(!Selecting)return;
  selectKey=-1;selectDelta=0;selectDev=IntPtr.Zero;ResetPad();CapturePointer();
 }
 void BeginSelect(int k,IntPtr dev){
  ThreadInfo f=CurrentFocus();
  if(f.focus==IntPtr.Zero||f.active!=GetForegroundWindow()||Modified()||Vendor()||ctrl||recording||paused||testing)return;
  ClearPending();generation++;checkingEdit=false;queuedDelta=editRest=0;
  selectEpoch++;selectStart=watch.ElapsedMilliseconds;selectKey=k;selectDev=dev;selectWin=f.active;selectFocus=f.focus;CapturePointer();
 }
 void ExtendText(bool left,int steps){
  if(!MatchSelection()){StopSelect();return;}
  focus[4]=selectWin;TextStep(4,left?"SelectLeft":"SelectRight",steps);
 }
 void FinishSelect(int k,IntPtr dev){
  if(selectKey!=k||selectDev!=dev)return;
  if(MatchSelection())EndStroke(watch.ElapsedMilliseconds,true);
  StopSelect();
 }
 void Wheel(int delta){
  CancelScroll();
  if(Selecting){
   if(!MatchSelection()){StopSelect();return;}
   selectDelta+=delta;int steps=selectDelta/120;selectDelta%=120;
   if(steps!=0)ExtendText(steps>0,Math.Min(12,Math.Abs(steps)));
   return;
  }
  if(testing){testInfo=delta>0?"滚轮   ·   向上":"滚轮   ·   向下";return;}
  if(secondWheel||paused||delta==0||ctrl||recording)return;
  IntPtr w=GetForegroundWindow();
  // In Task View only the low-level wheel path may issue arrows.
  if(TaskView(w)||openingUntil>watch.ElapsedMilliseconds)return;
  CaretWheel(w,delta);
 }
 MouseFilter viewFilter;
 IntPtr viewHook,viewTarget,openingFrom;
 static int ViewDelta(int delta){return Math.Max(-120,Math.Min(120,delta));}
 bool CanRouteView(){return !secondWheel&&!paused&&!testing&&!ctrl&&!recording&&!Selecting;}
 void StopViewWheel(){
  if(viewHook!=IntPtr.Zero){UnhookWindowsHookEx(viewHook);viewHook=IntPtr.Zero;}
  viewTarget=wheelWindow=openingFrom=IntPtr.Zero;
  earlySteps=remainder=0;openingUntil=0;
 }
 void StartViewWheel(){
  if(viewHook!=IntPtr.Zero)return;
  CancelScroll();generation++;checkingEdit=false;queuedDelta=editRest=0;
  if(viewFilter==null)viewFilter=FilterViewWheel;
  viewHook=InstallMouseFilter(14,viewFilter,GetModuleHandle(null),0);
 }
 IntPtr FilterViewWheel(int code,IntPtr msg,IntPtr data){
  // Never inject keys from the hook. Drain the signed deltas on the UI timer.
  if(code>=0&&msg.ToInt32()==0x20a&&CanRouteView()){
   IntPtr w=GetForegroundWindow();
   bool opening=openingUntil>watch.ElapsedMilliseconds;
   if((viewTarget!=IntPtr.Zero&&viewTarget==w)||(opening&&(w==openingFrom||TaskView(w)))){
    int delta=Marshal.ReadInt16(data,10);
    if(delta!=0){
     // The controller sends +/-600 for a single detent. Cap per packet,
     // before accumulation, so two consecutive notches still count twice.
     delta=ViewDelta(delta);
     earlySteps=Math.Max(-3840,Math.Min(3840,earlySteps+delta));
     return new IntPtr(1);
    }
   }
  }
  return CallNextHookEx(viewHook,code,msg,data);
 }
 void CheckOpening(){
  if(!CanRouteView()){if(viewHook!=IntPtr.Zero||openingUntil!=0)StopViewWheel();return;}
  IntPtr w=GetForegroundWindow();
  if(!TaskView(w)){
   if(openingUntil>watch.ElapsedMilliseconds)return;
   if(viewHook!=IntPtr.Zero||openingUntil!=0)StopViewWheel();
   return;
  }
  if(viewTarget!=w){
   if(viewTarget!=IntPtr.Zero)StopViewWheel();
   if(Vendor()){StopViewWheel();return;}
   StartViewWheel();viewTarget=w;openingUntil=0;openingFrom=IntPtr.Zero;
  }
  if(earlySteps!=0){
   int delta=earlySteps;earlySteps=0;
   if(!Vendor())MoveSelection(w,delta);
  }
 }
 static readonly string[] padNames={"Pad.single","Pad.double","Pad.triple","Pad.hold","Pad.up","Pad.down","Pad.left","Pad.right"};
 static readonly string[] padLabels={"单击","双击","三击","长按","上滑","下滑","左滑","右滑"};
 int distance=220,caretRate=100,scrollRate=100;bool pressOnly=false;
 int padTaps,travel,sx,sy;
 bool pressed,stroke,swiped;
 long pressAt,tapDue,strokeAt,movedAt;
 IntPtr tapWin,pressWin,strokeWin;
 void ResetPad(){CancelScroll();padTaps=0;pressed=stroke=swiped=false;tapDue=0;travel=0;}
 void PadAction(int n,IntPtr win){
  string a=bindings[16+n];
  if(selftest){observed+=padLabels[n]+" ";return;}
  if(testing){var val=padBoxes[n].SelectedIndex;testInfo="触摸板 · "+padLabels[n]+"   →   "+(val>0?captions[val]:"仅原生操作");return;}
  if(Selecting){
   if(win==selectWin&&(n==6||n==7))ExtendText(n==6,1);
   return;
  }
  if(n>=4&&!secondPad)return;
  if(a=="None"||win==IntPtr.Zero||win!=GetForegroundWindow()||paused||held!=IntPtr.Zero||ctrl||recording||Modified()||Vendor())return;
  if(panel!=null&&panel.Handle==win&&a!="TogglePad"&&a!="ToggleWheel")return;
  focus[4]=win;Execute(4,a);
 }
 void TapFlush(long now){
  if(padTaps>0&&now>=tapDue&&!pressed){
   int n=padTaps-1;padTaps=0;PadAction(n,tapWin);
  }
 }
 readonly System.Windows.Forms.Timer glide=new System.Windows.Forms.Timer{Interval=10};
 int inertiaLevel=2,pendingInertia;
 int pendingWheel,runY,runSamples;
 long lastWheel,runTime,coastFrame;
 double speedY,launch,coastFraction,recentSpeed;
 int reverseTravel;long peakAt;
 IntPtr scrollWindow;
 Point scrollOrigin;
 void CancelScroll(){
  glide.Stop();pendingWheel=0;launch=coastFraction=speedY=0;
  runY=runSamples=reverseTravel=0;recentSpeed=0;scrollWindow=IntPtr.Zero;
 }
 bool SampleSlide(int dy,long now){
  if(!smoothPad||inertiaLevel==0||dy==0)return true;
  if(runSamples>0&&now-runTime>100){CancelScroll();axisRest=0;}
  if(runY*dy<0){
   reverseTravel+=Math.Abs(dy);
   if(reverseTravel<8)return false;
   CancelScroll();axisRest=0;
  }
  reverseTravel=0;
  double dt=runSamples==0?20:Math.Max(10,now-runTime);
  double instant=Math.Min(5,Math.Abs(dy)/dt);
  speedY=runSamples==0?instant:0.58*speedY+0.42*instant;
  runTime=now;runSamples++;runY+=dy;
  if(speedY>=recentSpeed||now-peakAt>115){recentSpeed=speedY;peakAt=now;}
  if(recentSpeed<0.55)launch=0;
  return true;
 }
 void QueueScroll(IntPtr win,int amount){
  if(!smoothPad){mouse_event(0x0800,0,0,amount,UIntPtr.Zero);return;}
  if(scrollWindow!=IntPtr.Zero&&(scrollWindow!=win||pendingWheel*amount<0||launch*amount<0))CancelScroll();
  scrollWindow=win;lastWheel=watch.ElapsedMilliseconds;GetPhysicalCursorPos(out scrollOrigin);
  double gain=inertiaLevel==0?1:1.35+Math.Min(1.35,Math.Max(0,recentSpeed-0.45)*0.75)*inertiaLevel/2;
  pendingWheel=Math.Max(-900,Math.Min(900,pendingWheel+(int)Math.Round(amount*gain)));
  launch=0;coastFraction=0;coastFrame=lastWheel+55;
  if(inertiaLevel>0&&runSamples>=2&&Math.Abs(runY)>=85&&recentSpeed>=0.68){
   double v=Math.Min(4.8,Math.Min(Math.Abs(runY)/85.0,recentSpeed)*155/AxisStep(true));
   launch=Math.Sign(amount)*v*(0.50+0.30*inertiaLevel);
  }
  if(!glide.Enabled)glide.Start();
 }
 int CoastDelta(long now){
  if(launch==0||now<=coastFrame)return 0;
  double tau=115+115*inertiaLevel;
  long t=now-lastWheel-55;
  if(now-coastFrame>130||t>3.3*tau){launch=0;return 0;}
  double dt=now-coastFrame;coastFrame=now;
  coastFraction+=launch*tau*(Math.Exp(-(t-dt)/tau)-Math.Exp(-t/tau));
  int n=(int)coastFraction;coastFraction-=n;return n;
 }
 void ScrollFrame(){
  long now=watch.ElapsedMilliseconds;
  if((launch==0&&now-lastWheel>300)||paused||testing||ctrl||recording||
     held!=IntPtr.Zero||Selecting||!secondPad||Modified()||GetAsyncKeyState(16)<0||
     scrollWindow!=GetForegroundWindow()){CancelScroll();return;}
  Point at;
  if(now-lastWheel>55&&GetPhysicalCursorPos(out at)&&(Math.Abs(at.X-scrollOrigin.X)>40||Math.Abs(at.Y-scrollOrigin.Y)>40)){
   CancelScroll();return;
  }
  int remaining=Math.Abs(pendingWheel);
  int amount=Math.Sign(pendingWheel)*Math.Min(remaining,Math.Min(inertiaLevel>0&&recentSpeed>=0.68?75:36,Math.Max(10,(remaining+2)/3)));
  pendingWheel-=amount;
  int output=Math.Max(-115,Math.Min(115,amount+CoastDelta(now)));
  if(output!=0)mouse_event(0x0800,0,0,output,UIntPtr.Zero);
  if(pendingWheel==0&&launch==0){glide.Stop();scrollWindow=IntPtr.Zero;}
 }
 int trackAxis,axisRest;
 static bool TextMove(string action){
  return action=="CaretLeft"||action=="CaretRight"||action=="SelectLeft"||action=="SelectRight";
 }
 static bool PageScroll(string action){return action=="ScrollUp"||action=="ScrollDown";}
 int AxisStep(bool vertical){
  int rate=vertical?(testing?scrollSlider.Value:scrollRate):(testing?caretSlider.Value:caretRate);
  return ((vertical?10000:5500)+rate/2)/rate;
 }
 void TrackSlide(int dx,int dy,IntPtr win){
  if(!Selecting&&!secondPad&&!testing||win!=strokeWin||paused||selftest)return;
  if(!Selecting&&(testing?padMode.Checked:pressOnly)&&!pressed)return;
  int x=Math.Abs(sx),y=Math.Abs(sy);
  bool vertical=trackAxis==2||trackAxis==0&&y>x;
  if(vertical&&Selecting)return;
  int step=AxisStep(vertical),baseDir=vertical?4:6;
  if(vertical&&!testing&&!SampleSlide(dy,movedAt))return;
  int parts=vertical&&smoothPad?8:1;
  if(trackAxis==0){
   int pos=vertical?sy:sx;
   if(Math.Abs(pos)<(parts==1?step:Math.Min(32,Math.Max(18,step/4)))||Math.Abs(pos)*2<Math.Min(x,y)*3)return;
   int n=baseDir+(pos<0?0:1);
   string action=testing?actions[padBoxes[n].SelectedIndex]:bindings[16+n];
   if(!Selecting&&!(vertical?PageScroll(action):TextMove(action)))return;
   if(!vertical)CancelScroll();
   trackAxis=vertical?2:1;axisRest=pos*parts;padTaps=0;swiped=pressed;
  }else{
   int delta=vertical?dy:dx;
   if(delta*axisRest<0&&Math.Abs(delta)>=step/3)axisRest=0;
   axisRest+=delta*parts;
  }
  int count=axisRest/step;axisRest%=step;
  if(count==0)return;
  int dir=baseDir+(count<0?0:1),steps=Math.Min(10*parts,Math.Abs(count));
  if(testing){PadAction(dir,win);return;}
  if(Selecting){ExtendText(dir==6,steps);return;}
  string a=bindings[16+dir];
  if(held!=IntPtr.Zero||ctrl||recording||Modified()||Vendor()||
     win!=GetForegroundWindow()||(panel!=null&&panel.Handle==win))return;
  if(vertical){
   if(PageScroll(a)&&GetAsyncKeyState(16)>=0)
    QueueScroll(win,(a=="ScrollUp"?120:-120)*steps/parts);
  }else if(TextMove(a)){focus[4]=win;TextStep(4,a,steps);}
 }
 void PadData(int flags,int dx,int dy,long now,IntPtr win){
  if(dx!=0||dy!=0)NoteMotion(dx,dy,now);
  if((flags&1)!=0){
   if(pinned&&(glide.Enabled||now-lastSlide<190)){
    CancelClicks();lastSlide=now;
    flags&=~1;
   }
  }
  if((flags&1)!=0){CancelScroll();
   if(pressed)ResetPad();
   TapFlush(now);pressed=true;pressAt=now;pressWin=win;travel=0;stroke=swiped=false;
   if(testing)testInfo="触摸板 · 按下";
  }
  if(dx!=0||dy!=0){
   if(pressed)travel+=Math.Abs(dx)+Math.Abs(dy);
   if(glide.Enabled&&(now-movedAt>100||Math.Abs(dx)>Math.Abs(dy)*2&&Math.Abs(dx)>20))CancelScroll();
   if(stroke&&now-movedAt>165)EndStroke(now,true);
   if(!stroke){
    CancelScroll();trackAxis=axisRest=0;stroke=true;strokeAt=now;sx=sy=0;strokeWin=win;
   }
   movedAt=now;sx+=dx;sy+=dy;
   TrackSlide(dx,dy,win);
   if(!pressed&&padTaps>0&&(Math.Abs(sx)+Math.Abs(sy)>36))padTaps=0;
  }
  if((flags&2)!=0&&pressed){
   EndStroke(now,true);pressed=false;
   if(pressWin!=win||travel>28||swiped||pinned&&(now-lastSlide<190||glide.Enabled)){padTaps=0;swiped=false;return;}
   stroke=false;
   if(now-pressAt>=550){padTaps=0;PadAction(3,win);return;}
   if(padTaps>0&&tapWin!=win)padTaps=0;
   tapWin=win;padTaps++;tapDue=now+330;
   if(padTaps>=3||(!testing&&bindings[18]=="None"&&(padTaps==2||bindings[17]=="None"))){
    int n=padTaps-1;padTaps=0;PadAction(n,win);
   }
  }
 }
 void EndStroke(long now,bool force){
  if(!stroke||(!force&&now-movedAt<165))return;
  if(!testing&&!selftest&&!secondPad&&!Selecting){stroke=false;return;}
  stroke=false;
  if(trackAxis!=0)return;
  int x=Math.Abs(sx),y=Math.Abs(sy),major=Math.Max(x,y);
  // A slow continuous action must never fall back to the quick-swipe threshold.
  int direction=x>y?(sx<0?6:7):(sy<0?4:5);
  string mapped=testing?actions[padBoxes[direction].SelectedIndex]:bindings[16+direction];
  if(!selftest&&(x>y?(Selecting||TextMove(mapped)):PageScroll(mapped)))return;
  int threshold=testing?(int)padDistance.Value:distance;
  bool require=testing?padMode.Checked:pressOnly&&!Selecting;
  if(movedAt-strokeAt>370||major<threshold||major*2<Math.Min(x,y)*3||require&&!pressed||swiped){
   if(testing)testInfo="移动 "+major+"   ·   "+(require&&!pressed?"请按住触摸板滑动":"未达到快速直滑条件");return;
  }
  padTaps=0;swiped=pressed;
  PadAction(x>y?(sx<0?6:7):(sy<0?4:5),strokeWin);
 }
 void PadTick(long now){
  if(pressed&&now-pressAt>15000){ResetPad();return;}
  EndStroke(now,false);TapFlush(now);
 }
 ComboBox[] padBoxes=new ComboBox[8];NumericUpDown padDistance;CheckBox padMode;
 [StructLayout(LayoutKind.Sequential)] struct ClipBox{
  public int left,top,right,bottom;
  public bool Same(ClipBox b){return left==b.left&&top==b.top&&right==b.right&&bottom==b.bottom;}
 }
 [DllImport("user32.dll")]static extern bool GetClipCursor(out ClipBox box);
 [DllImport("user32.dll")]static extern bool ClipCursor(ref ClipBox box);
 [DllImport("user32.dll",EntryPoint="ClipCursor")]static extern bool ClearClip(IntPtr none);
 [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr w,int id,uint modifiers,uint key);
 [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr w,int id);
 const int escapeId=0x303a;
 readonly object pinGate=new object();
 System.Threading.Timer guard;
 ClipBox fixedBox;
 volatile bool pinned;
 bool escReady;
 long heartbeat;
 static bool ScreenFree(ClipBox box){
  Rectangle screen=SystemInformation.VirtualScreen;
  return box.left<=screen.Left&&box.top<=screen.Top&&box.right>=screen.Right&&box.bottom>=screen.Bottom;
 }
 void ReleaseClip(){
  lock(pinGate){
   if(!pinned)return;
   ClipBox current;
   if(GetClipCursor(out current)&&current.Same(fixedBox))ClearClip(IntPtr.Zero);
   pinned=false;
  }
 }
 void GuardPointer(object ignored){
  lock(pinGate){
   if(!pinned||watch.ElapsedMilliseconds-heartbeat<1600)return;
   ReleaseClip();
  }
 }
 // Only while the shared pointer is fixed. Low-level left events have no device id.
 delegate IntPtr MouseFilter(int code,IntPtr message,IntPtr data);
 [DllImport("user32.dll",EntryPoint="SetWindowsHookExW",SetLastError=true)]
 static extern IntPtr InstallMouseFilter(int kind,MouseFilter proc,IntPtr module,uint tid);
 [DllImport("user32.dll")]static extern bool UnhookWindowsHookEx(IntPtr handle);
 [DllImport("user32.dll")]static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetModuleHandle(string name);
 MouseFilter filterProc;IntPtr filterHandle;
 bool leftWaiting,discardLeft;
 long lastSlide=-1000,leftStart;
 int motionUnits;long motionTime=-1000;
 IntPtr leftWin,leftTarget;
 struct StaticTap {public long due;public IntPtr foreground,target;}
 readonly System.Collections.Generic.Queue<StaticTap> staticTaps=new System.Collections.Generic.Queue<StaticTap>();
 void CancelClicks(){
  staticTaps.Clear();discardLeft=true;padTaps=0;
 }
 void NoteMotion(int dx,int dy,long now){
  if(!pinned)return;
  if(now-motionTime>120)motionUnits=0;
  motionTime=now;motionUnits+=Math.Abs(dx)+Math.Abs(dy);
  if(motionUnits>=12){lastSlide=now;CancelClicks();}
 }
 bool FilterLeft(bool down,long now,IntPtr foreground,IntPtr target){
  if(!pinned)return false;
  if(down){
   leftWaiting=true;leftStart=now;leftWin=foreground;leftTarget=target;
   discardLeft=glide.Enabled||now-lastSlide<190||Selecting||foreground==IntPtr.Zero||target==IntPtr.Zero;
   if(discardLeft){CancelClicks();lastSlide=now;}
   if(glide.Enabled)CancelScroll();
   return true;
  }
  if(!leftWaiting)return false;
  leftWaiting=false;
  if(!discardLeft&&!glide.Enabled&&now-lastSlide>=190&&now-leftStart<10000&&
     foreground==leftWin&&target==leftTarget&&staticTaps.Count<4)
   staticTaps.Enqueue(new StaticTap{due=now+85,foreground=leftWin,target=leftTarget});
  return true;
 }
 IntPtr FilterMouse(int code,IntPtr msg,IntPtr data){
  try{
   int m=msg.ToInt32();
   if(code>=0&&pinned&&(m==0x201||m==0x202)&&(Marshal.ReadInt32(data,12)&1)==0){
    if(FilterLeft(m==0x201,watch.ElapsedMilliseconds,GetForegroundWindow(),WindowFromPoint(gesturePin)))return new IntPtr(1);
   }
  }catch{CancelClicks();}
  return CallNextHookEx(filterHandle,code,msg,data);
 }
 void FlushClicks(long now){
  if(staticTaps.Count==0||now<staticTaps.Peek().due)return;
  StaticTap tap=staticTaps.Dequeue();
  if(!pinned||!secondPad||testing||paused||Selecting||glide.Enabled||now-lastSlide<190||
     now-tap.due>170||tap.foreground!=GetForegroundWindow()||tap.target!=WindowFromPoint(gesturePin))return;
  mouse_event(0x0006,0,0,0,UIntPtr.Zero);
 }
 void FreePointer(){
  if(filterHandle!=IntPtr.Zero){UnhookWindowsHookEx(filterHandle);filterHandle=IntPtr.Zero;}
  leftWaiting=false;CancelClicks();lastSlide=motionTime=-1000;motionUnits=0;
  ReleaseClip();
  if(guard!=null){guard.Dispose();guard=null;}
  if(escReady){if(IsHandleCreated)UnregisterHotKey(Handle,escapeId);escReady=false;}
 }
 bool PinPointer(){
  if(paused||testing||selftest)return false;
  ClipBox current;Point at;
  if(!GetClipCursor(out current)||!ScreenFree(current)||!GetPhysicalCursorPos(out at))return false;
  if(!RegisterHotKey(Handle,escapeId,0x4000,27))return false;
  escReady=true;
  lock(pinGate){
   fixedBox=new ClipBox{left=at.X,top=at.Y,right=at.X+1,bottom=at.Y+1};
   heartbeat=watch.ElapsedMilliseconds;
   guard=new System.Threading.Timer(GuardPointer,null,200,200);
   pinned=ClipCursor(ref fixedBox);
   if(!pinned||!GetClipCursor(out current)||!current.Same(fixedBox)){FreePointer();return false;}
   gesturePin=at;havePin=true;haveCandidate=false;
   if(filterProc==null)filterProc=FilterMouse;
   filterHandle=InstallMouseFilter(14,filterProc,GetModuleHandle(null),0);
   if(filterHandle==IntPtr.Zero){FreePointer();return false;}
   return true;
  }
 }
 void UnlockPad(){
  FreePointer();
  if(!secondPad)return;
  secondPad=false;StopSelect();ClearPending();CapturePointer();fx=fy=0;
  RefreshModes();
 }
 void CheckPointer(){
  if(!escReady)return;
  lock(pinGate){
   heartbeat=watch.ElapsedMilliseconds;
   ClipBox current;
   if(pinned&&GetClipCursor(out current)){
    if(current.Same(fixedBox))return;
    if(ScreenFree(current)&&ClipCursor(ref fixedBox))return;
   }
  }
  UnlockPad();
 }
 // Raw mouse counts are not screen pixels. Hold a known position across strokes.
 Point gesturePin,pinCandidate;
 bool havePin,haveCandidate;
 long lastPadMove=-1000;
 IntPtr otherMouse;
 void CapturePointer(){
  haveCandidate=false;
  havePin=GetPhysicalCursorPos(out gesturePin);
 }
 void ObservePointer(){
  if(pinned||paused||testing||(!Selecting&&!secondPad))return;
  Point at;
  if(watch.ElapsedMilliseconds-lastPadMove<180||!GetPhysicalCursorPos(out at))return;
  // Discard isolated observations while a new WM_INPUT is waiting in the queue.
  if(haveCandidate&&pinCandidate==at){gesturePin=at;havePin=true;}
  pinCandidate=at;haveCandidate=true;
 }
 void RestorePointer(long now){
  lastPadMove=now;haveCandidate=false;
  if(!havePin){CapturePointer();return;}
  Point at;
  if(GetPhysicalCursorPos(out at)&&at!=gesturePin&&!SetPhysicalCursorPos(gesturePin.X,gesturePin.Y))
   havePin=false;
 }
 void Touch(IntPtr b,int offset,IntPtr dev){
  if(dev==IntPtr.Zero||paused&&!testing)return;
  int flags=Marshal.ReadInt16(b,offset+4);
  int dx=Marshal.ReadInt32(b,offset+12),dy=Marshal.ReadInt32(b,offset+16);
  bool moved=dx!=0||dy!=0;
  if(glide.Enabled&&(flags&0x0415)!=0){if(pinned&&(flags&1)!=0){CancelClicks();lastSlide=watch.ElapsedMilliseconds;}CancelScroll();}
  if(dev!=mouseDev){
   if(dev==otherMouse||!IsOurDevice(dev)){
    otherMouse=dev;
    if(!pinned&&moved&&(Selecting||secondPad))CapturePointer();
    return;
   }
   mouseDev=dev;
  }
  if(moved||flags!=0)battery.ActionAt(DateTime.UtcNow);
  if((flags&0x0400)!=0)Wheel(Marshal.ReadInt16(b,offset+6));
  if((Marshal.ReadInt16(b,offset)&1)!=0)return;
  long now=watch.ElapsedMilliseconds;
  bool pin=!testing&&(Selecting||secondPad&&(!pressOnly||pressed||(flags&1)!=0));
  if(moved&&pin&&!pinned)RestorePointer(now);
  if(moved&&pinned&&(ctrl||recording))NoteMotion(dx,dy,now);
  if(Math.Abs((long)dx)>512||Math.Abs((long)dy)>512)return;
  if(((flags&3)!=0||moved)&&!ctrl&&!recording)PadData(flags,dx,dy,now,GetForegroundWindow());
  if(paused||!moved)return;
  if(pin){
   if(glide.Enabled&&havePin)scrollOrigin=gesturePin;
   return;
  }
  int percent=preview==0?speed:preview;
  if(percent!=100){
   int x=Delta(dx,percent,ref fx),y=Delta(dy,percent,ref fy);
   Point p;if((x!=0||y!=0)&&GetPhysicalCursorPos(out p))SetPhysicalCursorPos(p.X+x,p.Y+y);
  }
  if(secondPad&&pressOnly&&!pinned)CapturePointer();
 }
 bool secondPad,secondWheel;
 Pill padIndicator,wheelIndicator;
 ToolStripMenuItem padItem,wheelItem;
 void RefreshModes(){
  if(padIndicator!=null&&!padIndicator.IsDisposed){
   padIndicator.Text="触摸板   "+(secondPad?"四向手势":"移动指针")+"  ↔";
   wheelIndicator.Text="滚轮   "+(secondWheel?"普通滚动":"智能识别")+"  ↔";
   padIndicator.primary=secondPad;wheelIndicator.primary=secondWheel;
   padIndicator.Invalidate();wheelIndicator.Invalidate();
  }
  if(padItem!=null){padItem.Text="切换触摸板模式   "+(secondPad?"四向手势":"移动指针");wheelItem.Text="切换滚轮模式   "+(secondWheel?"普通滚动":"智能识别");}
  if(!ctrl&&!recording)tray.Text=Ready();
 }
 void ToggleMode(bool pad){
  if(pad){
   if(secondPad){UnlockPad();Alert(6);return;}
   if(!selftest&&!PinPointer()){if(!paused&&!testing)Tip("无法安全固定指针，请检查 Esc 热键或其他程序的鼠标限制。");return;}
   secondPad=true;ResetPad();fx=fy=0;
  }
  else{secondWheel=!secondWheel;StopViewWheel();generation++;checkingEdit=false;queuedDelta=editRest=0;until[3]=0;}
  RefreshModes();
  Alert(pad?6:7);
  // Mode changes update the tray and settings without a notification.
 }

 [DllImport("user32.dll")] static extern void mouse_event(uint flags,int dx,int dy,int data,UIntPtr extra);
 void TextStep(int k,string action,int steps=1){
  int epoch=selectEpoch;
  IntPtr win=focus[k];ThreadInfo info=CurrentFocus();
  if(win==IntPtr.Zero||info.active!=win||info.focus==IntPtr.Zero||Modified())return;
  bool pad=k==4&&secondPad;long at=watch.ElapsedMilliseconds;
  ThreadPool.QueueUserWorkItem(delegate{
   bool combo;
   if(!CheckInput(info,out combo,k==4?caretPolicy:0)||combo)return;
   try{BeginInvoke((Action)delegate{
    if(epoch!=selectEpoch||watch.ElapsedMilliseconds-at>450||paused||testing||ctrl||recording||held!=IntPtr.Zero||
       (pad&&!secondPad)||GetForegroundWindow()!=win||CurrentFocus().focus!=info.focus||Modified()||Vendor())return;
    bool left=action.EndsWith("Left");
    if(action.StartsWith("Select")&&GetAsyncKeyState(16)>=0){
     try{SendKeys.SendWait((left?"+{LEFT ":"+{RIGHT ")+steps+"}");}catch{}
    }else{
     byte key=(byte)(left?37:39),scan=(byte)(left?75:77);
     for(int j=0;j<steps;j++){keybd_event(key,scan,1,UIntPtr.Zero);keybd_event(key,scan,3,UIntPtr.Zero);}
    }
   });}catch{}
  });
 }
 void Execute(int k,string action){
  switch(action){
   case "ScrollUp":case "ScrollDown":
    if(!Modified()&&GetAsyncKeyState(16)>=0)mouse_event(0x0800,0,0,action=="ScrollUp"?120:-120,UIntPtr.Zero);
    return;
   case "CaretLeft":case "CaretRight":case "SelectLeft":case "SelectRight":TextStep(k,action);return;
   case "TogglePad":ToggleMode(true);return;
   case "ToggleWheel":ToggleMode(false);return;
   case "None":return;
   case "Board":Board();return;
   case "Codex":
    foreach(var p in Process.GetProcessesByName("Codex"))if(p.MainWindowHandle!=IntPtr.Zero){ShowWindowAsync(p.MainWindowHandle,5);SetForegroundWindow(p.MainWindowHandle);return;}
    Tip("未找到 Codex 窗口");return;
   case "Maximize":ShowWindowAsync(focus[k],IsZoomed(focus[k])?9:3);return;
   case "Windows":
    if(TaskView(focus[k])){ViewKey(focus[k],13);return;}
    StopViewWheel();
    if(CanRouteView()){
     openingFrom=focus[k];openingUntil=watch.ElapsedMilliseconds+850;StartViewWheel();
    }
    keybd_event(91,91,1,UIntPtr.Zero);keybd_event(9,15,0,UIntPtr.Zero);keybd_event(9,15,2,UIntPtr.Zero);keybd_event(91,91,3,UIntPtr.Zero);return;
  }
  string[] names={"Enter","ShiftEnter","Backspace","Undo","Copy","Paste","Redo","Escape","Tab","Space","Left","Right","SelectAll","Cut","Find","Save","Home","End","Up","Down","Delete","NewTab","CloseTab","SwitchTab","Screenshot"};
  string[] keys={"{ENTER}","+{ENTER}","{BACKSPACE}","^z","^c","^v","^y","{ESC}","{TAB}"," ","{LEFT}","{RIGHT}","^a","^x","^f","^s","{HOME}","{END}","{UP}","{DOWN}","{DELETE}","^t","^w","^{TAB}","{PRTSC}"};
  int index=Array.IndexOf(names,action);if(index>=0)try{SendKeys.SendWait(keys[index]);if(action=="Enter")Alert(8);if(action=="Paste")diag[12].Set();}catch{Tip("当前窗口无法接收按键");}
 }
 [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
 static int Px(int n,float scale){return (int)Math.Round(n*scale,MidpointRounding.AwayFromZero);}
 static Rectangle Physical(Rectangle r,float scale){
  return Rectangle.FromLTRB(Px(r.Left,scale),Px(r.Top,scale),Px(r.Right,scale),Px(r.Bottom,scale));
 }
 static Font UiFont(float pt,bool bold,float scale){
  return new Font("Microsoft YaHei UI",pt*96f/72f*scale,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
 }
 class SharpForm:Form{
  struct Element{public Control c;public Rectangle bounds;public float pt;public bool bold;}
  Element[] layout;
  public float zoom=1;
  bool adapting;
  public SharpForm(){DoubleBuffered=true;}
  public void CaptureLayout(){
   layout=new Element[Controls.Count];
   for(int i=0;i<Controls.Count;i++){
    Control c=Controls[i];
    layout[i]=new Element{c=c,bounds=c.Bounds,pt=c.Font.Size*72f/96f,bold=c.Font.Bold};
   }
   uint dpi=GetDpiForWindow(Handle);
   Adapt(dpi==0?96:(int)dpi);
  }
  public void Adapt(int dpi){
   if(adapting||layout==null||dpi<72||dpi>768)return;
   adapting=true;SuspendLayout();
   try{
    zoom=dpi/96f;
    AutoScroll=false;
    var desired=new Size(Px(974,zoom),Px(642,zoom));
    ClientSize=desired;
    foreach(var item in layout){
     var c=item.c;
     c.Font=UiFont(item.pt,item.bold,zoom);
     c.Bounds=Physical(item.bounds,zoom);
     var combo=c as ComboBox;
     if(combo!=null)combo.DropDownHeight=Px(290,zoom);
     c.Invalidate();
    }
    var available=Screen.FromHandle(Handle).WorkingArea;
    if(!verifyLayout&&(Width>available.Width||Height>available.Height)){
     Size=new Size(Math.Min(Width,available.Width),Math.Min(Height,available.Height));
     AutoScrollMinSize=desired;AutoScroll=true;
    }
   }finally{ResumeLayout(true);adapting=false;Invalidate(true);}
  }
  public bool verifyLayout;
  protected override void WndProc(ref Message m){
   if(m.Msg==0x2E0&&layout!=null&&!adapting&&!verifyLayout){
    var origin=new Point(Marshal.ReadInt32(m.LParam),Marshal.ReadInt32(m.LParam,4));
    int dpi=(int)(m.WParam.ToInt64()&65535);
    base.WndProc(ref m);
    Location=origin;
    Adapt(dpi);return;
   }
   base.WndProc(ref m);
  }
 }

 Form panel;
 EventWaitHandle openSettings;
 static string openName=@"Local\VoiceKeySettings303A";
 static Color ink=Color.FromArgb(25,47,67),teal=Color.FromArgb(0,114,112);
 static Color surface=Color.White,offFill=Color.FromArgb(213,228,230),hoverFill=Color.FromArgb(220,237,238),accent=teal;
 static bool Dark(){
  try{return (int)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1)==0;}catch{return false;}
 }
 static void Theme(bool dark){
  if(!dark)return;
  surface=Color.FromArgb(24,32,40);mist=Color.FromArgb(34,46,56);
  offFill=Color.FromArgb(59,78,91);hoverFill=Color.FromArgb(48,70,80);
  ink=Color.FromArgb(236,243,246);muted=Color.FromArgb(183,202,213);accent=Color.FromArgb(103,221,200);
 }

 Label TextAt(string text,int x,int y,int w,int h,bool bold){
  var a=new Label{Text=text,ForeColor=ink,AutoSize=false,TextAlign=ContentAlignment.MiddleLeft};
  if(bold)a.Font=new Font(panel.Font,FontStyle.Bold);
  a.SetBounds(x,y,w,h);panel.Controls.Add(a);return a;
 }
 ComboBox[] choices; TrackBar slider,caretSlider,scrollSlider;NumericUpDown timeout;
 void Populate(string[] set,int v,int t){
  for(int i=0;i<16;i++)choices[i].SelectedIndex=set[i]=="HoldSelect"?actions.Length+1:set[i]=="Voice"?actions.Length:Array.IndexOf(actions,set[i]);
  for(int i=0;i<8;i++)padBoxes[i].SelectedIndex=Array.IndexOf(actions,set[16+i]);
  pendingInertia=inertiaLevel;pendingSmooth=smoothPad;pendingPolicy=caretPolicy;caretSlider.Value=caretRate;scrollSlider.Value=scrollRate;padDistance.Value=distance;padMode.Checked=pressOnly;
  slider.Value=v;timeout.Value=t;
 }
 string[] Selection(){
  var a=new string[24];for(int i=0;i<16;i++)a[i]=choices[i].SelectedIndex==actions.Length+1?"HoldSelect":choices[i].SelectedIndex==actions.Length?"Voice":actions[choices[i].SelectedIndex];for(int i=0;i<8;i++)a[16+i]=actions[padBoxes[i].SelectedIndex];return a;
 }
 class DeviceView:Control{
  const int W=350,H=414,S=4;
  Bitmap scene;
  public int selected=4;
  public Action<int> pick;
  public DeviceView(){DoubleBuffered=true;Size=new Size(W,H);BackColor=mist;Cursor=Cursors.Hand;}
  // Original scalable diagram. No vendor mesh, textures or application files.
  static Bitmap Model(){
   var bmp=new Bitmap(W*S,H*S);
   using(var g=Graphics.FromImage(bmp)){
    g.ScaleTransform(S,S);
    g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
    var dark=Color.FromArgb(34,44,55);
    using(var grip=new SolidBrush(dark))
    using(var rim=new SolidBrush(Color.FromArgb(17,74,87)))
    using(var edge=new Pen(Color.FromArgb(11,87,91),1.3f))
    using(var face=new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(60,46,220,325),Color.FromArgb(68,224,197),Color.FromArgb(22,128,145),65f))
    using(var shell=Rounded(new Rectangle(63,54,218,312),34))
    using(var back=Rounded(new Rectangle(67,60,218,313),34))
    using(var side=Rounded(new Rectangle(62,55,64,310),30))
    using(var top=Rounded(new Rectangle(93,48,58,15),7))
    using(var mic=Rounded(new Rectangle(232,57,35,21),9))
    using(var knob=Rounded(new Rectangle(271,121,19,50),8))
    using(var pad=Rounded(new Rectangle(137,95,131,212),17))
    using(var inset=new SolidBrush(Color.FromArgb(65,185,255,241)))
    using(var light=new Pen(Color.FromArgb(200,219,255,251),1.5f)){
     g.FillPath(grip,top);g.FillPath(rim,back);g.FillPath(face,shell);g.DrawPath(edge,shell);
     g.FillPath(grip,side);g.FillPath(grip,mic);g.FillPath(grip,knob);
     for(int y=128;y<166;y+=5)g.DrawLine(Pens.Gray,275,y,286,y);
     for(int i=0;i<7;i++)g.FillEllipse(grip,144+i*11,72,5,5);
     g.FillPath(inset,pad);g.DrawPath(edge,pad);
     for(int i=0;i<5;i++){
      int h=10+(2-Math.Abs(2-i))*10;
      g.DrawLine(light,181+10*i,255-h/2,181+10*i,255+h/2);
     }
     g.DrawLine(light,76,137,76,148);
     g.DrawLine(light,80,137,80,148);
     g.DrawLine(light,84,137,84,148);
    }
   }
   return bmp;
  }
  protected override void Dispose(bool disposing){if(disposing&&scene!=null)scene.Dispose();base.Dispose(disposing);}
  static readonly Point[] markers={new Point(306,48),new Point(77,22),new Point(23,138),new Point(315,163),new Point(203,199)};
  static readonly Point[] anchors={new Point(253,67),new Point(109,55),new Point(65,143),new Point(284,142),new Point(203,199)};
  public int Hit(Point p){
   p=new Point((int)Math.Round(p.X*W/(double)Math.Max(1,Width)),(int)Math.Round(p.Y*H/(double)Math.Max(1,Height)));
   for(int i=0;i<5;i++)if(Math.Abs(p.X-markers[i].X)<(i<3?22:34)&&Math.Abs(p.Y-markers[i].Y)<23)return i;
   if(new Rectangle(138,97,135,207).Contains(p))return 4;
   if(new Rectangle(270,110,25,71).Contains(p))return 3;
   if(new Rectangle(226,30,62,73).Contains(p))return 0;
   if(new Rectangle(68,35,85,40).Contains(p))return 1;
   if(new Rectangle(48,85,29,126).Contains(p))return 2;return -1;
  }
  protected override void OnMouseMove(MouseEventArgs e){Cursor=Hit(e.Location)>=0?Cursors.Hand:Cursors.Default;}
  protected override void OnMouseClick(MouseEventArgs e){int i=Hit(e.Location);if(i>=0&&pick!=null)pick(i);}
  void DrawControls(Graphics g){
   using(var fill=new SolidBrush(Color.FromArgb(26,255,255,255)))
   using(var pen=new Pen(Color.White,2)){
    if(selected==4){Point[] poly={new Point(144,104),new Point(265,111),new Point(265,294),new Point(144,288)};g.FillPolygon(fill,poly);g.DrawPolygon(pen,poly);}
    if(selected==0)g.DrawLine(pen,238,46,274,91);
    if(selected==1)g.DrawLine(pen,84,62,136,51);
    if(selected==2)g.DrawLine(pen,59,110,59,169);
    if(selected==3)g.DrawArc(pen,258,117,32,52,-82,164);
   }
   float scale=Width/(float)W;using(var f=UiFont(9,true,scale))
   for(int i=0;i<5;i++){
    Point p=markers[i];bool sel=selected==i;
    int width=i<3?32:i==3?58:76;
    var rect=new Rectangle(p.X-width/2,p.Y-16,width,32);
    using(var pen=new Pen(sel?teal:Color.FromArgb(109,133,145),1.5f))
    using(var path=Rounded(rect,16))
    using(var brush=new SolidBrush(sel?teal:surface)){
     if(i!=4){g.DrawLine(pen,p,anchors[i]);g.FillEllipse(pen.Brush,anchors[i].X-3,anchors[i].Y-3,6,6);}
     g.FillPath(brush,path);g.DrawPath(pen,path);
     var saved=g.Save();g.ResetTransform();rect=Physical(rect,scale);
     TextRenderer.DrawText(g,new[]{"A","B","C","滚轮","触摸板"}[i],f,rect,sel?Color.White:ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);g.Restore(saved);
    }
   }
  }

  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   if(scene==null)scene=Model();
   g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
   g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
   g.DrawImage(scene,ClientRectangle,0,0,scene.Width,scene.Height,GraphicsUnit.Pixel);
   g.ScaleTransform(Width/(float)W,Height/(float)H);DrawControls(g);
  }
 }
 static System.Drawing.Drawing2D.GraphicsPath Rounded(Rectangle r,int rad){
  var p=new System.Drawing.Drawing2D.GraphicsPath();int d=2*rad;
  p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
 }
 static Color muted=Color.FromArgb(83,105,119),mist=Color.FromArgb(239,245,246);
 class Pill:Button{
  public bool primary;
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   g.Clear(BackColor);
   bool hover=ClientRectangle.Contains(PointToClient(Cursor.Position));
   using(var p=Rounded(new Rectangle(0,0,Width-1,Height-1),Math.Max(4,Height*8/36)))
   using(var b=new SolidBrush(primary?(hover?Color.FromArgb(0,95,94):teal):(hover&&Enabled?hoverFill:(BackColor==mist?surface:mist))))g.FillPath(b,p);
   TextRenderer.DrawText(g,Text,Font,ClientRectangle,!Enabled?muted:primary?Color.White:ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
   if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(4,4,Width-9,Height-9));
  }
 }
 Pill Make(string text,int x,int y,int w,bool filled){
  var b=new Pill{Text=text,primary=filled,Cursor=Cursors.Hand,FlatStyle=FlatStyle.Flat,BackColor=surface};
  b.FlatAppearance.BorderSize=0;b.SetBounds(x,y,w,36);panel.Controls.Add(b);return b;
 }
 Label Lab(string text,int x,int y,int w,int h,float fs,bool bold,Color color){
  var a=TextAt(text,x,y,w,h,bold);a.Font=UiFont(fs,bold,1);a.ForeColor=color;return a;
 }
 StepCombo Choice(string name,int x,int y,int width,bool voice,bool pad){
  var b=new StepCombo{Font=UiFont(10,false,1),DropDownStyle=ComboBoxStyle.DropDownList,IntegralHeight=false,DropDownHeight=290,AccessibleName=name,FlatStyle=FlatStyle.Flat,BackColor=mist,ForeColor=ink,Cursor=Cursors.Hand};
  b.Items.AddRange(captions);if(voice)b.Items.AddRange(new string[]{"语音输入","按住选中"});if(pad)b.Items[0]="仅原生操作";
  b.SetBounds(x,y,width,31);panel.Controls.Add(b);return b;
 }
 TrackBar RateRow(string label,int y,bool pointer){
  Lab(label,414,y,130,32,10,true,ink);
  var bar=new TrackBar{Minimum=pointer?50:25,Maximum=pointer?200:250,TickStyle=TickStyle.None,SmallChange=5,LargeChange=10,Value=100,BackColor=surface,AccessibleName=label,AutoSize=false};
  bar.SetBounds(547,y+2,244,30);panel.Controls.Add(bar);
  var value=Lab("100%",802,y,64,32,10,true,accent);
  Make("重置",871,y-2,64,false).Click+=delegate{bar.Value=100;};
  bar.ValueChanged+=delegate{value.Text=bar.Value+"%";if(pointer){preview=bar.Value;fx=fy=0;}};
  return bar;
 }
 void Compatibility(){
  float z=((SharpForm)panel).zoom;
  using(var f=new Form{Text="滑动兼容性",Icon=Icon,StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false,BackColor=surface,ForeColor=ink,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
   f.Font=UiFont(10,false,z);f.ClientSize=new Size(Px(522,z),Px(374,z));
   var title=new Label{Text="左右滑动与按住选中",ForeColor=ink,Bounds=Physical(new Rectangle(24,18,450,26),z)};
   var mode=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="光标识别方式",Bounds=Physical(new Rectangle(24,49,474,34),z)};
   mode.Items.AddRange(new string[]{"严格识别 · 仅可编辑文本","自动兼容 · 包含自绘窗口","宽松识别 · 包含未标明用途的面板"});
   mode.SelectedIndex=pendingPolicy;
   var note=new Label{Text="自动或宽松模式下，请先点入输入框。未识别出内部控件时，左右滑也可能切换列表项或图片。",ForeColor=muted,Bounds=Physical(new Rectangle(24,91,474,54),z)};
   var smooth=new CheckBox{Text="平滑滚动（分帧发送滚轮事件）",Checked=pendingSmooth,ForeColor=ink,Bounds=Physical(new Rectangle(24,151,474,32),z)};
   var desc=new Label{Text="快滑加速与惯性",ForeColor=ink,Bounds=Physical(new Rectangle(24,196,170,32),z)};
   var level=new ComboBox{AccessibleName="快滑加速与惯性",DropDownStyle=ComboBoxStyle.DropDownList,Bounds=Physical(new Rectangle(201,192,297,32),z)};
   level.Items.AddRange(new string[]{"关闭","轻柔","适中","较强"});level.SelectedIndex=pendingInertia;
   level.Enabled=smooth.Checked;smooth.CheckedChanged+=delegate{level.Enabled=smooth.Checked;};
   var hint=new Label{Text="快速长滑后逐渐减速，反向滑动可刹车。关闭平滑滚动时惯性停用。\n点击确定后，回到设置页保存并应用。",ForeColor=muted,Bounds=Physical(new Rectangle(24,240,474,72),z)};
   var ok=new Button{Text="确定",DialogResult=DialogResult.OK,Bounds=Physical(new Rectangle(395,318,103,36),z)};
   var cancel=new Button{Text="取消",DialogResult=DialogResult.Cancel,Bounds=Physical(new Rectangle(280,318,103,36),z)};
   f.Controls.AddRange(new Control[]{title,mode,note,smooth,desc,level,hint,ok,cancel});f.AcceptButton=ok;f.CancelButton=cancel;
   if(f.ShowDialog(panel)==DialogResult.OK){pendingInertia=level.SelectedIndex;pendingSmooth=smooth.Checked;pendingPolicy=mode.SelectedIndex;}
  }
 }
 void Settings(bool silent){
  if(panel!=null){panel.WindowState=FormWindowState.Normal;panel.Activate();return;}
  panel=new SharpForm{Text="OpenGrip  ·  手柄设置",Icon=this.Icon,Font=UiFont(10,false,1),BackColor=surface,StartPosition=FormStartPosition.CenterScreen,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedSingle,AutoScaleMode=AutoScaleMode.None,ClientSize=new Size(974,642),AutoScroll=false};
  panel.Paint+=delegate(object sender,PaintEventArgs e){
   float scale=((SharpForm)sender).zoom;var offset=((Form)sender).AutoScrollPosition;e.Graphics.TranslateTransform(offset.X,offset.Y);e.Graphics.ScaleTransform(scale,scale);
   using(var b=new SolidBrush(mist))e.Graphics.FillRectangle(b,0,0,382,642);
   using(var p=new Pen(Color.FromArgb(50,muted))){
    e.Graphics.DrawLine(p,410,565,945,565);
    if(buzzEnabled!=null&&buzzEnabled.Visible){
     foreach(int y in new[]{125,200,343,452})e.Graphics.DrawLine(p,414,y,935,y);
     foreach(int y in new[]{233,362,525})e.Graphics.DrawLine(p,28,y,354,y);
    }
   }
  };
  Lab("OpenGrip",28,19,162,37,17,true,ink).BackColor=mist;
  batteryButton=Make("电量  "+battery.Summary(DateTime.UtcNow),190,18,173,true);
  batteryButton.BackColor=mist;batteryButton.Click+=delegate{PowerPage();};
  int sidebar=panel.Controls.Count;
  padIndicator=Make("",19,470,171,false);wheelIndicator=Make("",194,470,169,false);
  padIndicator.BackColor=wheelIndicator.BackColor=mist;
  padIndicator.Click+=delegate{ToggleMode(true);};wheelIndicator.Click+=delegate{ToggleMode(false);};RefreshModes();
  var view=new DeviceView{Location=new Point(16,54)};panel.Controls.Add(view);
  var hint=Lab("四向手势固定鼠标，按 Esc 恢复移动",10,513,362,28,10,false,muted);hint.BackColor=mist;hint.TextAlign=ContentAlignment.MiddleCenter;

  var test=new CheckBox{Text="试按检测",AutoSize=true,ForeColor=accent,BackColor=mist};test.Location=new Point(28,576);panel.Controls.Add(test);
  status=Lab("仅检测映射，原生点击仍生效",28,604,345,25,9,false,muted);status.BackColor=mist;
  test.CheckedChanged+=delegate{if(test.Checked)UnlockPad();ClearPending();testing=test.Checked;CapturePointer();testInfo="请操作手柄";status.Text=testing?testInfo:"仅检测映射，原生点击仍生效";};
  int sidebarEnd=panel.Controls.Count;
  var tabs=new Pill[7];
  string[] items={"A 键","B 键","C 键","滚轮","触摸板","音频模型","震动提醒"};
  int[] positions={414,474,534,594,662,743,841},widths={55,55,55,63,76,93,94};
  for(int j=0;j<7;j++){tabs[j]=Make(items[j],positions[j],24,widths[j],false);tabs[j].AccessibleRole=AccessibleRole.PageTab;}
  tabs[6].Name="vibrationPage";
  tabs[5].Name="audioPage";
  tabs[4].Name="padPage";
  var heading=Lab("触摸板",412,78,149,40,16,true,ink);
  var note=Lab("",414,119,530,28,9.5f,false,muted);
  int start=panel.Controls.Count;
  Lab("按压",414,161,218,30,11,true,accent);
  Lab("滑动",686,161,205,30,11,true,accent);
  for(int i=0;i<8;i++){
   int x=414+i/4*270,y=203+i%4*42;
   Lab(padLabels[i],x,y,60,27,10,false,ink);
   padBoxes[i]=Choice("触摸板"+padLabels[i],x+56,y,192,false,true);
  }
  slider=RateRow("指针速度",371,true);
  caretSlider=RateRow("左右光标灵敏度",413,false);
  scrollSlider=RateRow("上下滚动灵敏度",455,false);
  Lab("快滑触发距离",414,500,126,30,10,true,ink);
  padDistance=new NumericUpDown{Minimum=60,Maximum=800,Increment=20,Value=220,AccessibleName="快滑触发距离",Bounds=new Rectangle(547,501,90,30)};
  panel.Controls.Add(padDistance);
  padMode=new CheckBox{Text="仅按住时识别滑动",AutoSize=true,Location=new Point(685,503),ForeColor=ink};panel.Controls.Add(padMode);
  Lab("四向模式仅保留静止点击，惯性滚动时按下可刹车。Esc 解锁。",414,532,526,25,9,false,muted);
  Make("滑动兼容性",547,584,130,false).Click+=delegate{Compatibility();};
  int end=panel.Controls.Count;
  choices=new ComboBox[16];
  for(int i=0;i<16;i++)choices[i]=Choice(items[i/4]+gestures[i%4],565,177+i%4*58,353,i%4==3,false);
  int headers=panel.Controls.Count;
  for(int j=0;j<4;j++)Lab(new[]{"单击","双击","三击","长按"}[j],416,175+j*58,115,32,11,true,ink);
  Lab("三击等待",416,426,126,30,10,true,accent);
  timeout=new NumericUpDown{Minimum=500,Maximum=900,Increment=20,AccessibleName="三击等待毫秒"};timeout.SetBounds(565,426,95,30);panel.Controls.Add(timeout);
  Lab("毫秒，所有实体键共用",671,424,255,30,10,false,muted);
  Lab("只有绑定三击的按键才会延迟执行双击。",416,477,510,33,10,false,muted);
  int audioBegin=panel.Controls.Count;BuildAudio();
  int buzzBegin=panel.Controls.Count;BuildBuzz();
  int footer=panel.Controls.Count;var pageControls=new Control[footer];panel.Controls.CopyTo(pageControls,0);
  Action<int> choose=delegate(int n){
   panel.SuspendLayout();note.Visible=n!=6;
   for(int i=sidebar;i<sidebarEnd;i++)pageControls[i].Visible=n!=6;
   for(int i=0;i<7;i++){tabs[i].primary=i==n;tabs[i].AccessibleDescription=i==n?"当前标签":"";tabs[i].Invalidate();}
   buzzPageActive=n==6;view.selected=n;view.Invalidate();heading.Text=n==5?"本机音频模型":n==6?"提醒场景":items[n];
   note.Text=new[]{"拇指操作，长按可使用语音输入。","长按选中时，左右滑动或转动滚轮选字，松开保留选区。","中指操作，可分别设置退格、撤销和复制。","智能识别可选窗口、移光标和选列表。普通滚动只保留系统滚动。","四向模式锁定指针，左右移光标，上下滚动，Esc 解锁。","用于所有绑定了「语音输入」的长按操作，保存后生效。","每个场景可单独设置，回车和微信语音仅反馈按键操作。"}[n];
   for(int i=start;i<end;i++)pageControls[i].Visible=n==4;
   for(int i=headers;i<audioBegin;i++)pageControls[i].Visible=n<4;
   for(int i=audioBegin;i<buzzBegin;i++)pageControls[i].Visible=n==5;
   for(int i=buzzBegin;i<footer;i++)pageControls[i].Visible=n==6&&(!(pageControls[i] is Pill)||pageControls[i].Enabled);
   if(n==6&&test.Checked)test.Checked=false;
   for(int i=0;i<16;i++)choices[i].Visible=i/4==n;
   ResetPad();testInfo="等待手势";panel.ResumeLayout(true);panel.Invalidate();
  };
  view.pick=choose;
  for(int i=0;i<7;i++){int j=i;tabs[i].Click+=delegate{choose(j);};}
  Make("全部恢复默认",414,584,122,false).Click+=delegate{BuzzDefaults();Populate(Defaults(),100,620);pendingInertia=2;pendingSmooth=true;pendingPolicy=1;caretSlider.Value=scrollSlider.Value=100;padDistance.Value=220;padMode.Checked=false;AudioSelection(false,0,"auto",false);};
  var cancel=Make("取消",688,584,91,false);cancel.Click+=delegate{panel.Close();};panel.CancelButton=cancel;
  string before=null;
  Func<string> state=()=>string.Join(",",Selection())+"|"+slider.Value+"|"+timeout.Value+"|"+pendingInertia+"|"+pendingSmooth+"|"+pendingPolicy+"|"+caretSlider.Value+"|"+scrollSlider.Value+"|"+padDistance.Value+"|"+padMode.Checked+"|"+sourceBox.SelectedIndex+"|"+modelBox.SelectedIndex+"|"+languageBox.SelectedIndex+"|"+resultBox.SelectedIndex;
  Make("保存并应用",790,584,145,true).Click+=delegate{
   try{if(state()!=before||!File.Exists(config))SaveConfig(Selection(),slider.Value,(int)timeout.Value);SaveBuzz();panel.Close();Tip("设置已保存并应用");}
   catch(Exception e){MessageBox.Show(e.Message,"保存失败");}
  };
  panel.FormClosed+=delegate{preview=0;fx=fy=0;ClearPending();testing=false;panel=null;status=null;};
  Populate(bindings,speed,interval);choose(4);before=state();
  foreach(Control c in panel.Controls){
   if(c is NumericUpDown||c is ComboBox){c.BackColor=mist;c.ForeColor=ink;}
   if(c is CheckBox&&c!=buzzEnabled)c.ForeColor=ink;
  }
  ((SharpForm)panel).verifyLayout=silent;
  ((SharpForm)panel).CaptureLayout();
  if(!silent){panel.Show();panel.Activate();}
 }
 void ValidateBuild(){
  selftest=true;ReadConfig();Settings(true);
  var clock=DateTime.UtcNow;
  var power=new PowerLog(Path.Combine(Application.StartupPath,"sample"));
  power.Report(clock,3,101,0,0);
  if(power.Fresh(clock))throw new Exception("invalid battery");
  power.Report(clock,3,64,0,0);
  if(power.recording||!power.Fresh(clock)||Directory.Exists(power.folder))throw new Exception("history default");
  power.SetRecording(true);
  if(!new PowerLog(power.folder).recording)throw new Exception("history persistence");
  power.ActionAt(clock);power.Report(clock,3,63,0,0);
  if(power.mode!="使用"||power.Fresh(clock.AddSeconds(6)))throw new Exception("battery freshness");
  for(int n=1;n<=65;n++)power.Report(clock.AddSeconds(n),3,62,0,0);
  if(power.mode!="待机")throw new Exception("idle");
  power.Report(clock.AddSeconds(66),3,62,1,0);
  if(power.mode!="接电"||power.failed)throw new Exception("USB");
  power.SetRecording(false);
  long revision=power.revision;
  power.Report(clock.AddSeconds(67),3,61,0,0);power.Break();
  if(power.revision!=revision||power.pct!=61||new PowerLog(power.folder).recording||!Directory.Exists(power.folder))throw new Exception("history off");
  if(ViewDelta(600)!=120||ViewDelta(-600)!=-120||ViewDelta(60)!=60||ViewDelta(0)!=0)throw new Exception("Task View wheel");
  if(Defaults()[20]!="ScrollDown"||Defaults()[21]!="ScrollUp")throw new Exception("natural scrolling");
  int shiftEnter=Array.IndexOf(actions,"ShiftEnter");
  if(shiftEnter<0||actions.Length!=captions.Length||captions[shiftEnter]!="换行（Shift+Enter）")throw new Exception("Shift+Enter");
  if(!File.Exists(config)&&string.Join(",",bindings)!=string.Join(",",Defaults()))throw new Exception("defaults");
  var form=(SharpForm)panel;form.StartPosition=FormStartPosition.Manual;form.Location=new Point(-20000,-20000);form.ShowInTaskbar=false;form.Show();form.Hide();form.Show();Application.DoEvents();
  DeviceView view=null;foreach(Control c in form.Controls)if(c is DeviceView)view=(DeviceView)c;
  var dir=Application.StartupPath;
  using(var log=new StreamWriter(Path.Combine(dir,"layout.log"))){
   if(actions.Length!=captions.Length||bindings.Length!=24)throw new Exception("action count");
   log.WriteLine("DPI "+GetDpiForWindow(form.Handle)+" client "+form.ClientSize);
   foreach(int dpi in new[]{96,120,144,192,144}){
    form.Adapt(dpi);float z=dpi/96f;
    if(form.ClientSize!=new Size(Px(974,z),Px(642,z)))throw new Exception("client size "+form.ClientSize);
    for(int page=0;page<7;page++){
     view.pick(page);form.Refresh();
     foreach(Control c in form.Controls){
      if(!c.Visible)continue;
      if(!form.ClientRectangle.Contains(c.Bounds))throw new Exception("clipped "+c.Text);
      if(c is Label||c is Button){
       Size m=TextRenderer.MeasureText(c.Text,c.Font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine);
       if(m.Width>c.Width||m.Height>c.Height)log.WriteLine("overflow "+dpi+" "+page+" "+c.Text+" "+m+" "+c.Size);
      }
     }
     if(padBoxes[0].Visible!=(page==4)||timeout.Visible!=(page<4)||sourceBox.Visible!=(page==5)||buzzPick[0].Visible!=(page==6)||view.Visible==(page==6))throw new Exception("visibility page="+page+" panel="+form.Visible+" pad="+padBoxes[0].Visible+" time="+timeout.Visible+" audio="+sourceBox.Visible);
     for(int k=0;k<12;k++)if(previewBuzz[k].Visible!=(page==6&&buzzPick[k].value!=0))throw new Exception("preview visibility");
     if((dpi==96||dpi==144)&&(page==0||page==4||page==5||page==6))using(var pic=new Bitmap(form.Width,form.Height)){
      var invisible=new System.Collections.Generic.Dictionary<Control,Point>();
      foreach(Control c in form.Controls)if(!c.Visible){invisible.Add(c,c.Location);c.Location=new Point(-4000,-4000);}
      form.DrawToBitmap(pic,new Rectangle(0,0,pic.Width,pic.Height));pic.Save(Path.Combine(dir,"page"+page+"-"+dpi+".png"));foreach(var pair in invisible)pair.Key.Location=pair.Value;
     }
    }
    int j=0;foreach(Point q in new[]{new Point(306,48),new Point(77,22),new Point(23,138),new Point(315,163),new Point(203,199)}){
     if(view.Hit(new Point(Px(q.X,z),Px(q.Y,z)))!=j++)throw new Exception("hit");
    }
    if(string.Join(",",Selection())!=string.Join(",",bindings))throw new Exception("mapping");
    log.WriteLine("ok "+dpi+" "+form.ClientSize+" "+view.Size);
   }
  }
  SaveConfig(Selection(),slider.Value,(int)timeout.Value);
  ReadConfig();
  if(string.Join(",",Selection())!=string.Join(",",bindings))throw new Exception("round trip");
  if(buzzOn)throw new Exception("automatic vibration default");
  foreach(int v in new[]{1,2,3,0}){
   buzzPick[2].Choose(v);
   if(previewBuzz[2].Visible!=(v!=0))throw new Exception("preview toggle");
  }
  buzzPick[2].Choose(1);buzzLimit.Value=30;SaveBuzz();
  buzzStyle[2]=0;lowLevel=20;ReadBuzz();
  if(buzzStyle[2]!=1||lowLevel!=30)throw new Exception("vibration settings");
  panel.Dispose();
 }

 // Passive receiver telemetry. Do not query or wake the handheld.
 class PowerLog {
  public readonly string folder;
  public long revision;
  public int pct=-1,usb=-1;
  public DateTime last,heartbeat,activity,firstAction;
  public bool live,failed;
  public string mode="";
  DateTime begin;
  int start;
  public bool recording {get;private set;}
  string preference;
  public PowerLog(string dir){
   folder=dir;preference=Path.Combine(Path.GetDirectoryName(dir),"battery.ini");
   try{recording=File.Exists(preference)&&File.ReadAllText(preference).Trim()=="History=1";}catch{recording=false;}
  }
  public void SetRecording(bool on){
   if(recording==on)return;
   string tmp=preference+"."+Guid.NewGuid().ToString("N")+".tmp";
   File.WriteAllText(tmp,on?"History=1":"History=0");
   if(File.Exists(preference))File.Replace(tmp,preference,null);else File.Move(tmp,preference);
   if(recording)Flush();
   recording=on;mode="";firstAction=default(DateTime);revision++;
  }
  public void ActionAt(DateTime now){
   if(firstAction==default(DateTime))firstAction=now;
   activity=now;
  }
  public bool Fresh(DateTime now){return live&&(now-last).TotalSeconds<4;}
  public string Summary(DateTime now){
   if(pct<0)return "等待读数";
   return (Fresh(now)?"":"上次 ")+pct+"%"+(Fresh(now)&&usb==1?" · 接电":"");
  }
  public string FileFor(DateTime utc){return Path.Combine(folder,utc.ToLocalTime().ToString("yyyy-MM-dd")+".csv");}
  void Write(DateTime a,DateTime b,string kind,int from,int to){
   if(!recording||a>b||kind=="")return;
   try{
    Directory.CreateDirectory(folder);
    string f=FileFor(b);
    bool header=!File.Exists(f);
    using(var sw=new StreamWriter(f,true,new UTF8Encoding(true))){
     if(header)sw.WriteLine("开始时间,结束时间,状态,起始电量%,结束电量%,时长秒,净下降百分点");
     sw.WriteLine("{0},{1},{2},{3},{4},{5},{6}",a.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),b.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),kind,from,to,(long)Math.Round((b-a).TotalSeconds),from-to);
    }
    failed=false;revision++;
   }catch{failed=true;}
  }
  public void Flush(){
   if(recording&&mode!=""&&last>begin){Write(begin,last,mode,start,pct);begin=last;start=pct;}
  }
  public void Break(){
   Flush();live=false;mode="";heartbeat=activity=firstAction=default(DateTime);
  }
  public void Report(DateTime now,int status,int level,int cable,int age){
   double dt=(now-heartbeat).TotalSeconds;
   if(heartbeat!=default(DateTime)&&(dt<0||dt>5))Break();
   heartbeat=now;
   if(status!=3||age>1500||level>100||level<0||cable<0||cable>1){live=false;return;}
   double gap=(now-last).TotalSeconds;
   bool freshStart=mode=="";
   string next=cable==1?"接电":(now-activity).TotalSeconds<60?"使用":"待机";
   if(!recording){
    mode=next;usb=cable;live=true;last=now;pct=level;return;
   }
   if(!freshStart){
    if(usb!=cable||gap>4){
     Flush();
     bool quiet=firstAction==default(DateTime)||(now-firstAction).TotalSeconds<=3;
     string kind=usb!=cable?"插拔过渡":gap>=120&&quiet&&usb==0&&level<=pct?"待机估算":"读数间隔";
     Write(last,now,kind,pct,level);
     freshStart=true;
    }else if(mode!=next){
     Flush();begin=last;start=pct;
    }
   }
   if(freshStart){begin=now;start=level;Write(now,now,next,level,level);}
   firstAction=default(DateTime);mode=next;usb=cable;live=true;last=now;pct=level;
   if(level!=start||(now-begin).TotalSeconds>=60)Flush();
  }
 }
 readonly PowerLog battery=new PowerLog(Path.Combine(Application.StartupPath,"BatteryHistory"));
 ToolStripMenuItem batteryMenu;
 Pill batteryButton;
 long powerNext;
 Form powerForm;
 Label powerHead,powerHint;
 Label[] powerStats=new Label[3];
 ListView powerRows;
 string powerStamp;
 void PowerTick(){
  if(watch.ElapsedMilliseconds<powerNext)return;
  powerNext=watch.ElapsedMilliseconds+1000;
  DateTime now=DateTime.UtcNow;
  string s=battery.Summary(now);
  if(batteryMenu!=null&&batteryMenu.Text!="电量与耗电记录    "+s)batteryMenu.Text="电量与耗电记录    "+s;
  if(batteryButton!=null&&!batteryButton.IsDisposed&&batteryButton.Text!="电量  "+s)batteryButton.Text="电量  "+s;
  if(powerForm==null||powerForm.IsDisposed)return;
  powerHead.Text=s+"   "+(battery.Fresh(now)?(battery.usb==0?battery.mode+"中":""):"暂无实时数据");
  powerHint.Text=battery.failed?"记录写入失败，请检查目录权限":battery.pct<0?"请唤醒手柄，等待新读数":"上次有效读数  "+battery.last.ToLocalTime().ToString("MM-dd HH:mm:ss");
  string stamp=battery.revision.ToString()+now.Date.Ticks;
  if(stamp!=powerStamp){powerStamp=stamp;LoadPowerRows();}
 }
 static string PowerDuration(long sec){return sec<60?sec+" 秒":(sec/3600>0?sec/3600+" 小时 ":"")+(sec/60%60)+" 分";}
 void LoadPowerRows(){
  long[] seconds=new long[3];int[] drop=new int[3];
  var rows=new System.Collections.Generic.List<ListViewItem>();
  try{
   for(int day=0;day<7;day++){
    var file=battery.FileFor(DateTime.Today.AddDays(-day).AddHours(12).ToUniversalTime());
    if(!File.Exists(file))continue;
    string[] lines=File.ReadAllLines(file);
    for(int i=lines.Length-1;i>=1;i--){
     string[] p=lines[i].Split(',');long duration;int delta;
     if(p.Length!=7||p[1].Length<19||!long.TryParse(p[5],out duration)||!int.TryParse(p[6],out delta))continue;
     int k=p[2]=="使用"?0:p[2]=="待机"?1:p[2]=="待机估算"?2:-1;
     if(k>=0&&duration>0){seconds[k]+=duration;drop[k]+=delta;}
     if(rows.Count<150)rows.Add(new ListViewItem(new[]{p[1].Substring(5,14),p[2],p[3]+"% → "+p[4]+"%",duration==0?"起点":PowerDuration(duration)}));
    }
   }
   powerRows.BeginUpdate();
   try{powerRows.Items.Clear();powerRows.Items.AddRange(rows.ToArray());}finally{powerRows.EndUpdate();}
   for(int k=0;k<3;k++){
    string rate=seconds[k]<1800?"不足 30 分钟":drop[k]<=0?"未测到净下降":(drop[k]*3600.0/seconds[k]).ToString("0.00")+" 点 / 小时";
    powerStats[k].Text=new[]{"使用","待机","待机估算"}[k]+"   "+PowerDuration(seconds[k])+"\n"+(seconds[k]==0?"等待样本":(drop[k]<0?"回升 ":"净降 ")+Math.Abs(drop[k])+" 点  ·  "+rate);
   }
  }catch{powerHint.Text="读取记录失败，请检查 CSV 文件";}
 }

 void PowerPage(){
  if(powerForm!=null&&!powerForm.IsDisposed){powerForm.WindowState=FormWindowState.Normal;powerForm.Activate();return;}
  var f=powerForm=new Form{Text="OpenGrip  ·  电量与耗电记录",Icon=Icon,BackColor=surface,ForeColor=ink,StartPosition=FormStartPosition.CenterScreen,AutoScaleMode=AutoScaleMode.None,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog,AutoScroll=true};
  float z=GetDpiForWindow(f.Handle)/96f;
  f.Font=UiFont(10,false,z);f.ClientSize=new Size(Px(800,z),Px(572,z));
  Func<string,int,int,int,int,bool,Label> label=(t,x,y,w,h,b)=>{
   var l=new Label{Text=t,Bounds=Physical(new Rectangle(x,y,w,h),z),ForeColor=b?ink:muted,Font=UiFont(10,b,z),TextAlign=ContentAlignment.MiddleLeft};
   f.Controls.Add(l);return l;
  };
  powerHead=label("",24,12,430,45,true);powerHead.Font=UiFont(17,true,z);powerHead.ForeColor=accent;
  powerHint=label("",446,18,330,32,false);powerHint.TextAlign=ContentAlignment.MiddleRight;
  label("近 7 天  ·  放电统计",24,66,350,25,true);
  var historySwitch=new CheckBox{Text="记录耗电历史",Checked=battery.recording,Cursor=Cursors.Hand,ForeColor=ink,BackColor=surface,Bounds=Physical(new Rectangle(424,60,184,33),z)};
  historySwitch.CheckedChanged+=delegate{
   try{battery.SetRecording(historySwitch.Checked);powerNext=0;PowerTick();}
   catch(Exception err){historySwitch.Checked=battery.recording;MessageBox.Show(f,err.Message,"无法保存记录开关");}
  };
  f.Controls.Add(historySwitch);
  var open=new Pill{Text="打开记录文件夹",BackColor=surface,primary=true,Bounds=Physical(new Rectangle(613,60,163,33),z),FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
  open.FlatAppearance.BorderSize=0;open.Click+=delegate{try{Directory.CreateDirectory(battery.folder);Process.Start(new ProcessStartInfo(battery.folder){UseShellExecute=true});}catch{powerHint.Text="无法打开记录目录";}};f.Controls.Add(open);
  for(int k=0;k<3;k++){
   var l=powerStats[k]=label("",24+k*254,104,244,73,false);l.Padding=new Padding(Px(9,z),0,0,0);l.BackColor=mist;l.ForeColor=ink;l.Font=UiFont(9.3f,false,z);
  }
  powerRows=new ListView{BackColor=surface,View=View.Details,FullRowSelect=true,HeaderStyle=ColumnHeaderStyle.Nonclickable,BorderStyle=BorderStyle.FixedSingle,Bounds=Physical(new Rectangle(24,191,752,251),z),ForeColor=ink};
  powerRows.Columns.Add("结束时间",Px(190,z));powerRows.Columns.Add("状态",Px(145,z));powerRows.Columns.Add("电量变化",Px(185,z));powerRows.Columns.Add("时长",Px(189,z));f.Controls.Add(powerRows);
  label("手柄操作后 60 秒内计为使用，之后计为待机。接电和插拔过渡不计入放电。",24,452,750,28,false);
  label("静置时若读数中断至少 2 分钟，恢复后按前后电量估算，单独列出。待机不代表硬件已休眠。",24,480,754,28,false);
  label("开关立即生效。关闭后保留历史，实时电量和低电量提醒仍可用。1 点 = 1 个电量百分点。",24,508,756,44,false);
  var area=Screen.FromHandle(f.Handle).WorkingArea;
  if(f.Height>area.Height||f.Width>area.Width)f.Size=new Size(Math.Min(f.Width,area.Width),Math.Min(f.Height,area.Height));
  f.FormClosed+=delegate{powerForm=null;};
  powerStamp=null;powerNext=0;PowerTick();f.Show();
 }


 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="CreateFileW")]
 static extern Microsoft.Win32.SafeHandles.SafeFileHandle OpenMotor(string path,uint access,uint share,IntPtr sec,uint mode,uint attrs,IntPtr template);
 static string MotorPath(IntPtr dev){
  var s=new StringBuilder(1024);uint n=1024;
  if(GetRawInputDeviceInfo(dev,0x20000007,s,ref n)==uint.MaxValue)return null;
  string path=s.ToString();
  return path.ToUpperInvariant().Contains(@"HID#VID_303A&PID_8001&MI_02&COL03#")?path:null;
 }
 static void MotorPulse(string path,int ms,int seq){
  if(path==null||ms<40||ms>450)throw new ArgumentException();
  var r=new byte[19]{3,2,5,4,2,(byte)seq,(byte)(seq>>8),0,2,0,(byte)ms,(byte)(ms>>8),0,0,0,0,0,0,0};
  using(var h=OpenMotor(path,0x40000000,3,IntPtr.Zero,3,0,IntPtr.Zero)){
   if(h.IsInvalid)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
   using(var stream=new FileStream(h,FileAccess.Write,19,false)){stream.Write(r,0,19);stream.Flush();}
  }
 }
 readonly string[] buzzNames={"Codex 本轮结束","Claude 本轮结束","语音键开始","语音键松开","本机转写成功","本机转写失败","切换触摸板模式","切换滚轮模式","触发回车／发送","电量偏低","接入充电线","拔下充电线"};
 readonly string[] buzzKeys={"Codex","Claude","VoiceStart","VoiceEnd","LocalOK","LocalFail","Pad","Wheel","Enter","Low","Plug","Unplug"};

 static readonly int[] lengths={0,90,180,350};
 int[] buzzStyle={2,2,0,0,0,0,0,0,0,3,0,0};
 bool buzzOn,lowSent;
 int lowLevel=20,lastCable=-1,sequence=Environment.TickCount&32767;
 string buzzFile=Path.Combine(Application.StartupPath,"vibration.ini"),motorDevice;
 IntPtr motorHandle;
 long lastBuzz=-5000,ackAt;
 int inFlight,waitingSeq;
 Label buzzMessage;

 void ReadBuzz(){
  if(!File.Exists(buzzFile))return;
  try{
   foreach(string row in File.ReadAllLines(buzzFile)){
    var a=row.Split('=');int v;
    if(a.Length!=2||!int.TryParse(a[1],out v))continue;
    int i=Array.IndexOf(buzzKeys,a[0]);
    if(i>=0&&v>=0&&v<lengths.Length)buzzStyle[i]=v;
    if(a[0]=="Enabled")buzzOn=v==1;
    if(a[0]=="LowPercent"&&v>=5&&v<=50)lowLevel=v;
   }
  }catch{buzzOn=false;}
 }
 void BuzzStatus(string s){if(buzzMessage!=null&&!buzzMessage.IsDisposed)buzzMessage.Text=s;}
 void Alert(int slot){
  if(buzzOn&&!testing&&!paused&&!selftest&&buzzStyle[slot]!=0)Pulse(buzzStyle[slot],false);
 }
 void Pulse(int style,bool manual){
  if(style<=0||style>=lengths.Length){if(manual)BuzzStatus("请先选一种震动时长。");return;}
  if(paused||testing||selftest){if(manual)BuzzStatus("请先恢复映射并关闭试按检测。");return;}
  if(motorDevice==null||!battery.Fresh(DateTime.UtcNow)){if(manual)BuzzStatus("请滑动手柄唤醒，等一秒再试。");return;}
  if(watch.ElapsedMilliseconds-lastBuzz<350||Interlocked.CompareExchange(ref inFlight,1,0)!=0){if(manual)BuzzStatus("请稍等片刻再试。");return;}
  string path=motorDevice;int ms=lengths[style];int id=sequence=sequence%65535+1;
  lastBuzz=watch.ElapsedMilliseconds;waitingSeq=id;ackAt=lastBuzz;
  if(manual)BuzzStatus("正在试震…");
  ThreadPool.QueueUserWorkItem(delegate{
   string error=null;
   try{if(Vendor())error="请退出原厂软件后再试。";else MotorPulse(path,ms,id);}
   catch(Exception e){error="无法发送："+e.Message;}
   finally{Interlocked.Exchange(ref inFlight,0);}
   try{BeginInvoke((Action)delegate{
    if(waitingSeq!=id)return;
    if(error!=null){waitingSeq=0;BuzzStatus(error);}
    else if(manual)BuzzStatus("已发送 "+ms+" 毫秒短时震动，请以实际手感为准。");
   });}catch{}
  });
 }
 void PowerAlerts(){
  if(!battery.Fresh(DateTime.UtcNow))return;
  int c=battery.usb;
  if(battery.pct>=lowLevel+3)lowSent=false;
  bool change=lastCable>=0&&lastCable!=c;
  lastCable=c;
  if(c==0&&battery.pct<=lowLevel&&!lowSent&&buzzOn&&buzzStyle[9]!=0&&!testing&&!paused){
   lowSent=true;Alert(9);return;
  }
  if(change)Alert(c==1?10:11);
 }
 class DurationPicker:Control{
  public int value;
  public Action changed;
  int hot=-1;
  static readonly string[] names={"关闭","短震","中震","长震"};
  public DurationPicker(){DoubleBuffered=true;TabStop=true;Cursor=Cursors.Hand;AccessibleRole=AccessibleRole.Slider;SetStyle(ControlStyles.Selectable,true);}
  public void Choose(int v){
   value=Math.Min(3,Math.Max(0,v));AccessibleDescription=names[value];Invalidate();if(changed!=null)changed();
  }
  protected override bool IsInputKey(Keys k){return k==Keys.Left||k==Keys.Right||base.IsInputKey(k);}
  protected override void OnKeyDown(KeyEventArgs e){
   if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right){Choose(value+(e.KeyCode==Keys.Left?-1:1));e.Handled=true;}
   else base.OnKeyDown(e);
  }
  protected override void OnMouseDown(MouseEventArgs e){if(e.Button==MouseButtons.Left){Focus();Choose(e.X*4/Width);}base.OnMouseDown(e);}
  protected override void OnMouseMove(MouseEventArgs e){int h=e.X*4/Width;if(h!=hot){hot=h;Invalidate();}base.OnMouseMove(e);}
  protected override void OnMouseLeave(EventArgs e){hot=-1;Invalidate();base.OnMouseLeave(e);}
  protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
  protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   for(int i=0;i<4;i++){
    bool on=value==i;
    Rectangle a=new Rectangle(i*Width/4,0,(i+1)*Width/4-i*Width/4-1,Height-1);
    if(i==hot)using(var bg=Rounded(a,Height/5))using(var paint=new SolidBrush(mist))g.FillPath(paint,bg);
    float d=Height*.55f,x=a.X+(a.Width-d)*.5f,y=(Height-d)*.5f;
    Color col=on?(i==0?muted:teal):i==hot?accent:Color.FromArgb(134,154,161);
    using(var pen=new Pen(col,Math.Max(1f,Height*.04f)))g.DrawEllipse(pen,x,y,d,d);
    if(on){
     using(var br=new SolidBrush(col))g.FillEllipse(br,x,y,d,d);
     using(var br=new SolidBrush(Color.White))g.FillEllipse(br,x+.31f*d,y+.31f*d,d*.38f,d*.38f);
    }
    if(on&&Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(a,-3,-3));
   }
  }
 }
 DurationPicker[] buzzPick;
 class AutoToggle:CheckBox{
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;g.Clear(mist);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   int h=Height*3/5,w=h*2,x=Width-w-3,y=(Height-h)/2;
   using(var path=Rounded(new Rectangle(x,y,w,h),h/2))using(var br=new SolidBrush(Checked?teal:Color.FromArgb(110,129,140)))g.FillPath(br,path);
   int p=Math.Max(2,h/8);g.FillEllipse(Brushes.White,x+(Checked?w-h:0)+p,y+p,h-2*p,h-2*p);
   TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,x-4,Height),ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
   if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(0,0,Width-1,Height-1),ink,mist);
  }
 }
 CheckBox buzzEnabled;
 NumericUpDown buzzLimit;
 Label buzzCount;
 bool buzzPageActive; Pill[] previewBuzz;
 void VibrationPage(){
  Settings(false);((Button)panel.Controls["vibrationPage"]).PerformClick();
 }
 void UpdateBuzzUI(){
  int count=0;
  for(int i=0;i<buzzPick.Length;i++){
   bool active=buzzPick[i].value>0;if(active)count++;
   previewBuzz[i].Enabled=active;previewBuzz[i].Visible=active&&buzzPageActive;
  }
  buzzCount.Text="已选 "+count+" 个场景，"+(buzzEnabled.Checked?"保存后自动提醒。":"自动震动已关闭。");
  buzzEnabled.Text="启用自动震动";buzzEnabled.BackColor=mist;buzzEnabled.Invalidate();
 }
 void BuildBuzz(){buzzPageActive=false;
  Action<string,int,int,bool> side=(s,y,size,b)=>{Lab(s,28,y,334,29,size,b,b?ink:muted).BackColor=mist;};
  side("震动提醒",88,15,true);
  buzzEnabled=new AutoToggle{Appearance=Appearance.Button,TextAlign=ContentAlignment.MiddleCenter,FlatStyle=FlatStyle.Flat,Font=UiFont(11,true,1),Checked=buzzOn,AccessibleName="启用自动震动",Cursor=Cursors.Hand,Bounds=new Rectangle(28,138,326,45)};
  buzzEnabled.FlatAppearance.BorderSize=0;panel.Controls.Add(buzzEnabled);
  buzzCount=Lab("",28,191,330,28,10,false,muted);buzzCount.BackColor=mist;
  side("低电量阈值",253,12,true);
  buzzLimit=new NumericUpDown{Minimum=5,Maximum=50,Increment=5,Value=lowLevel,AccessibleName="低电量百分比",Bounds=new Rectangle(230,253,86,30),BackColor=surface,ForeColor=ink};
  panel.Controls.Add(buzzLimit);Lab("%",327,252,38,29,11,false,ink).BackColor=mist;
  side("放电至阈值时只提醒一次。电量回升到",293,10,false);
  side("比阈值高 3 个百分点后，才会再次提醒。",318,10,false);
  side("试震",380,12,true);
  side("关闭自动震动时也能试震。",417,10,false);
  side("手柄休眠时，先滑动唤醒再试。",446,10,false);
  side("语音键和回车键只反馈按键操作。",475,10,false);
  buzzMessage=Lab("选中时长后，点击该行的「试震」。",28,538,328,75,10,true,accent);
  buzzMessage.BackColor=mist;buzzMessage.AutoEllipsis=true;
  for(int col=0;col<4;col++){
   var lbl=Lab(new[]{"关闭","短震","中震","长震"}[col],562+col*76,75,74,24,10,true,ink);
   lbl.TextAlign=ContentAlignment.MiddleCenter;
   var ms=Lab(new[]{"不提醒","90 ms","180 ms","350 ms"}[col],562+col*76,99,74,22,9,false,muted);
   ms.TextAlign=ContentAlignment.MiddleCenter;
  }
  buzzPick=new DurationPicker[12];previewBuzz=new Pill[12];
  for(int i=0;i<12;i++){
   int row=i,y=132+i*34+(i>=2?7:0)+(i>=6?7:0)+(i>=9?7:0);
   Lab(buzzNames[i],414,y,147,28,10,false,ink);
   var a=buzzPick[i]=new DurationPicker{Bounds=new Rectangle(562,y,302,28),Font=UiFont(9.5f,false,1),AccessibleName=buzzNames[i],BackColor=surface};
   panel.Controls.Add(a);a.Choose(buzzStyle[i]);a.changed=UpdateBuzzUI;
   var p=previewBuzz[i]=Make("试震",874,y,61,false);p.Height=28;p.Font=UiFont(9.5f,false,1);p.AccessibleName=buzzNames[i]+"试震";
   p.Click+=delegate{Pulse(buzzPick[row].value,true);};
  }
  buzzEnabled.CheckedChanged+=delegate{UpdateBuzzUI();};UpdateBuzzUI();
 }
 void BuzzDefaults(){
  int[] d={2,2,0,0,0,0,0,0,0,3,0,0};
  buzzEnabled.Checked=false;buzzLimit.Value=20;
  for(int i=0;i<12;i++)buzzPick[i].Choose(d[i]);
 }
 void SaveBuzz(){
  bool dirty=buzzOn!=buzzEnabled.Checked||lowLevel!=(int)buzzLimit.Value;
  for(int i=0;i<12;i++)dirty|=buzzStyle[i]!=buzzPick[i].value;
  if(!dirty)return;
  var rows=new System.Collections.Generic.List<string>();
  rows.Add("Enabled="+(buzzEnabled.Checked?1:0));rows.Add("LowPercent="+(int)buzzLimit.Value);
  for(int i=0;i<12;i++)rows.Add(buzzKeys[i]+"="+buzzPick[i].value);
  var tmp=buzzFile+"."+Guid.NewGuid().ToString("N")+".tmp";
  File.WriteAllLines(tmp,rows.ToArray());
  if(File.Exists(buzzFile))File.Replace(tmp,buzzFile,null);else File.Move(tmp,buzzFile);
  if(lowLevel!=(int)buzzLimit.Value)lowSent=false;
  ReadBuzz();
 }

 void Tick(){
  PowerTick();
  CheckPointer();ObservePointer();FlushClicks(watch.ElapsedMilliseconds);
  if(Selecting&&!MatchSelection())StopSelect();
  PadTick(watch.ElapsedMilliseconds);CheckOpening();
  if(openSettings.WaitOne(0))Settings(false);
  Flush(watch.ElapsedMilliseconds);
  if(testing&&status!=null&&status.Text!=testInfo)status.Text=testInfo;

  for(int i=0;i<2;i++)if(events[i].WaitOne(0)){
   string t=DateTime.Now.ToString("HH:mm:ss")+"  "+apps[i]+" 本轮已结束";
   Alert(i);history.Insert(0,t);if(history.Count>30)history.RemoveAt(30);Tip(t);System.Media.SystemSounds.Asterisk.Play();diag[10+i].Set();
  }
  if(held!=IntPtr.Zero&&(DateTime.UtcNow-since).TotalSeconds>120){Release();Tip("已超时释放");return;}

 }

 int voiceKey;DateTime[] releasedAt=new DateTime[4];
 int prevSeq=-1;
 void InputKey(IntPtr raw){
  if(paused&&!testing)return;
  uint header=(uint)(8+2*IntPtr.Size),size=0;
  GetRawInputData(raw,0x10000003,IntPtr.Zero,ref size,header);
  if(size<header+24||size>4096)return;
  IntPtr buf=Marshal.AllocHGlobal((int)size);
  try{
   if(GetRawInputData(raw,0x10000003,buf,ref size,header)==uint.MaxValue)return;
   IntPtr dev=Marshal.ReadIntPtr(buf,8);
   if(Marshal.ReadInt32(buf)==0){Touch(buf,(int)header,dev);return;}
   if(size<header+27||Marshal.ReadInt32(buf)!=2||Marshal.ReadInt32(buf,(int)header)!=19||!IsOurDevice(dev))return;
   for(int i=(int)header+8;i+19<=size;i+=19){
    if(Marshal.ReadByte(buf,i)==3&&Marshal.ReadByte(buf,i+1)==2&&Marshal.ReadByte(buf,i+2)==8&&Marshal.ReadByte(buf,i+3)==5&&Marshal.ReadInt16(buf,i+8)==9){
     if(motorDevice==null||motorHandle!=dev){motorDevice=MotorPath(dev);motorHandle=dev;lastCable=-1;}
     if(held!=IntPtr.Zero||Selecting||pressed)battery.ActionAt(DateTime.UtcNow);
     battery.Report(DateTime.UtcNow,Marshal.ReadByte(buf,i+10),Marshal.ReadByte(buf,i+11),Marshal.ReadByte(buf,i+12),(ushort)Marshal.ReadInt16(buf,i+17));PowerAlerts();continue;
    }
    if(Marshal.ReadByte(buf,i)==3&&Marshal.ReadByte(buf,i+1)==2&&Marshal.ReadByte(buf,i+2)==5&&Marshal.ReadByte(buf,i+3)==4&&Marshal.ReadByte(buf,i+4)==2&&waitingSeq!=0&&waitingSeq==(ushort)Marshal.ReadInt16(buf,i+5)&&watch.ElapsedMilliseconds-ackAt<3000){
     int rc=Marshal.ReadByte(buf,i+7);waitingSeq=0;BuzzStatus(rc==0?"设备已应答，请确认震动手感。":"设备返回状态 "+rc);continue;
    }
    if(Marshal.ReadByte(buf,i)!=4||Marshal.ReadByte(buf,i+1)!=2)continue;
    int seq=Marshal.ReadInt32(buf,i+4);
    if(prevSeq==seq)continue;prevSeq=seq;
    int id=Marshal.ReadByte(buf,i+2),action=Marshal.ReadByte(buf,i+3);
    int k=id==2?0:id==1?1:id==0?2:id==3?3:-1;
    last=DateTime.Now.ToString("HH:mm:ss")+" HID "+id+" / "+action;
    if(k<0)continue;
    battery.ActionAt(DateTime.UtcNow);
    CancelScroll();
    diag[2*k+(action==4?1:0)].Set();
    if(action==4){
     releasedAt[k]=DateTime.UtcNow;FinishSelect(k,dev);
     if(held==dev&&voiceKey==k){bool was=recording||ctrl;if(recording)Transcribe();Release();if(was)Alert(3);}
     continue;
    }
    if(escReady&&k==2&&action==1&&bindings[8]=="TogglePad"&&until[2]==0&&
       (DateTime.UtcNow-releasedAt[2]).TotalMilliseconds>=240){UnlockPad();Alert(6);continue;}
    if(held!=IntPtr.Zero||Selecting)continue;
    if(k==3&&action==1&&!testing&&bindings[12]=="Windows"){
     var window=GetForegroundWindow();
     if(TaskView(window)){until[k]=0;if(!Vendor())ViewKey(window,13);continue;}
     if(openingUntil>watch.ElapsedMilliseconds)continue;
    }
    if(action==3){
     until[k]=0;focus[k]=GetForegroundWindow();
     if(bindings[4*k+3]=="HoldSelect"&&!testing){BeginSelect(k,dev);continue;}
     if(bindings[4*k+3]=="Voice"&&!testing){
      if(Vendor())continue;
      voiceKey=k;held=dev;since=DateTime.UtcNow;Voice();if(recording||ctrl)Alert(2);
     }else Dispatch(k,3);
     continue;
    }
    if(action==1&&(DateTime.UtcNow-releasedAt[k]).TotalMilliseconds<240)continue;
    if(action==1||action==2)ClickEvent(k,action,GetForegroundWindow(),watch.ElapsedMilliseconds);
    else if(testing&&action!=5)testInfo=last;
   }
  }finally{Marshal.FreeHGlobal(buf);}
 }
 protected override void WndProc(ref Message m){
  if(m.Msg==0x312&&m.WParam.ToInt32()==escapeId){UnlockPad();Alert(6);return;}
  if((m.Msg==254&&m.WParam.ToInt32()==2)||m.Msg==17||m.Msg==126||
     (m.Msg==536&&m.WParam.ToInt32()==4))if(escReady)UnlockPad();
  if(m.Msg==254&&m.WParam.ToInt32()==2&&m.LParam==motorHandle){motorDevice=null;battery.Break();lastCable=-1;}
  if(m.Msg==254){mouseDev=otherMouse=IntPtr.Zero;CapturePointer();ClearPending();prevSeq=-1;}
  if(m.Msg==536&&(m.WParam.ToInt32()==4||m.WParam.ToInt32()==18))battery.Break();
  if(m.Msg==255)InputKey(m.LParam);
  if((m.Msg==254 && m.WParam.ToInt32()==2 && held==m.LParam)||m.Msg==17||m.Msg==536)Release();
  base.WndProc(ref m);
 }
 OpenGrip(){
  Theme(Path.GetFileName(Application.ExecutablePath)=="Verify.exe"?File.Exists(Path.Combine(Application.StartupPath,"dark.flag")):Dark());
  for(int j=0;j<13;j++)diag[j]=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\VoiceKeyCheck_303A_"+j);
  openSettings=new EventWaitHandle(false,EventResetMode.AutoReset,openName);
  var mouse=new Device{page=1,usage=2,flags=0x2100,hwnd=Handle};
  var d=new Device{page=0xff00,usage=1,flags=0x2100,hwnd=Handle};
  if(!RegisterRawInputDevices(new Device[]{d,mouse},2,(uint)Marshal.SizeOf(d)))throw new Exception("Raw Input 注册失败");
  this.Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);tray.Icon=this.Icon;tray.Text=Ready();
  var menu=new ContextMenuStrip();
  var settings=menu.Items.Add("按键与触摸板设置",null,delegate{Settings(false);});
  settings.Font=new Font(menu.Font,FontStyle.Bold);
  ReadBuzz();menu.Items.Add("震动提醒",null,delegate{VibrationPage();});
  batteryMenu=new ToolStripMenuItem("电量与耗电记录");batteryMenu.Click+=delegate{PowerPage();};menu.Items.Add(batteryMenu);
  tray.DoubleClick+=delegate{Settings(false);};
  var pause=new ToolStripMenuItem("暂停映射"){CheckOnClick=true};
  pause.CheckedChanged+=delegate{UnlockPad();ClearPending();Release();battery.Break();paused=pause.Checked;CapturePointer();tray.Text=Ready();};
  for(int i=0;i<2;i++)events[i]=new EventWaitHandle(false,EventResetMode.AutoReset,Signal(i));
  offline=new ToolStripMenuItem("使用本机识别"){CheckOnClick=true};
  menu.Items.Add("本机音频模型",null,delegate{Settings(false);((Button)panel.Controls["audioPage"]).PerformClick();});
  offline.CheckedChanged+=delegate{if(local==offline.Checked)return;local=offline.Checked;Release();if(sourceBox!=null&&!sourceBox.IsDisposed)sourceBox.SelectedIndex=local?1:0;};
  padItem=new ToolStripMenuItem();wheelItem=new ToolStripMenuItem();
  padItem.Click+=delegate{ToggleMode(true);};wheelItem.Click+=delegate{ToggleMode(false);};
  menu.Items.Add(padItem);menu.Items.Add(wheelItem);RefreshModes();
  menu.Items.Add(offline);menu.Items.Add("最近完成",null,delegate{Board();});
  menu.Items.Add("按键检测",null,delegate{Tip(last+(Vendor()?" · 官方程序运行中，映射停用":""));});
  menu.Items.Add("查看配置文件",null,delegate{if(File.Exists(config))Process.Start(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+config+"\"");else Tip("首次保存设置后生成 keys.txt");});
  menu.Items.Add("重新加载按键",null,delegate{LoadBindings();});
  menu.Items.Add(pause);menu.Items.Add("退出",null,delegate{if(busy){Tip("请等待本机识别结束");return;}Application.ExitThread();});
  tray.ContextMenuStrip=menu;tray.Visible=true;LoadBindings();
  glide.Tick+=delegate{ScrollFrame();};
  timer.Interval=25;timer.Tick+=delegate{Tick();};timer.Start();
  Application.ThreadExit+=delegate{battery.Break();StopViewWheel();FreePointer();Release();glide.Dispose();tray.Dispose();};
 }
 [STAThread] static void Main(string[] args){
  if(args.Length==1&&(args[0]=="--codex"||args[0]=="--claude")){
   try{using(var ev=EventWaitHandle.OpenExisting(Signal(args[0]=="--codex"?0:1)))ev.Set();}catch{}return;
  }
  bool first;using(var mutex=new Mutex(true,"Local\\WhisWeixinKey_303A8001"+(Path.GetFileName(Application.ExecutablePath)=="Verify.exe"?"_verify":"")+"",out first)){
   if(!first){if(args.Length>0&&args[0]=="--test")Environment.Exit(5);try{using(var e=EventWaitHandle.OpenExisting(openName))e.Set();}catch{}return;}
   Application.EnableVisualStyles();
   using(var app=new OpenGrip()){
    if(args.Length>0&&args[0]=="--test"){using(var ev=EventWaitHandle.OpenExisting(Signal(0)))ev.Set();
     if(!app.events[0].WaitOne(1000))Environment.Exit(2);
     if(Path.GetFileName(Application.ExecutablePath)=="Verify.exe"&&File.Exists(Path.Combine(Application.StartupPath,"test-only.flag")))try{app.ValidateBuild();}catch(Exception e){File.WriteAllText(Path.Combine(Application.StartupPath,"error.txt"),e.ToString());Environment.Exit(3);}
     app.tray.Dispose();return;}
    if(Array.IndexOf(args,"--gestures")>=0)app.ToggleMode(true);
    if(Array.IndexOf(args,"--plain-wheel")>=0)app.ToggleMode(false);
    if(args.Length==0||args[0]=="--settings")app.Settings(false);
    if(args.Length>0&&args[0]=="--vibration")app.VibrationPage();
    if(args.Length>0&&args[0]=="--battery")app.PowerPage();
    if(args.Length>0&&args[0]=="--audio"){app.Settings(false);app.BeginInvoke((Action)delegate{app.panel.Show();((Button)app.panel.Controls["audioPage"]).PerformClick();});}
    if(args.Length>0&&args[0]=="--pad"){app.Settings(false);((Button)app.panel.Controls["padPage"]).PerformClick();}
    try{Application.Run();}finally{app.StopViewWheel();app.FreePointer();}
   }
  }
 }
}
