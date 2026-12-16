using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.IO;
using System.Management;
using System.Windows.Forms;
using System.Drawing;
using System.Security.Principal;
using System.Net;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace WinTrans {
 public class NetworkInfo { public string Nombre {get;set;} public string Id {get;set;} public uint Indice {get;set;} public bool DHCP {get;set;} public string[] IP {get;set;} public string[] Mascara {get;set;} public string[] PuertaEnlace {get;set;} public string[] DNS {get;set;} }
 public class Report { public List<Resource> Resources {get;set;} public bool DesktopMoved {get;set;} public int Version {get;set;} public string Fecha {get;set;} public string Equipo {get;set;} public string Usuario {get;set;} public string Windows {get;set;} public string GrupoODominio {get;set;} public bool EnDominio {get;set;} public string Escritorio {get;set;} public string Sincronizacion {get;set;} public List<NetworkInfo> Red {get;set;} public List<string> Programas {get;set;} public List<string> Compartidas {get;set;} public List<string> Conexiones {get;set;} public List<string> Notas {get;set;} }
 static class Data {
  static JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = 20000000, RecursionLimit = 50 };
  static string S(object v) { return v == null ? "" : Convert.ToString(v); }
  static string[] A(object v) { return v as string[] ?? new string[0]; }
  static IEnumerable<ManagementObject> Query(string q) { using(var search = new ManagementObjectSearcher(q)) using(var results = search.Get()) { var list = new List<ManagementObject>(); foreach(ManagementObject x in results) list.Add(x); return list; } }
  public static List<NetworkInfo> Networks() { var list = new List<NetworkInfo>(); foreach(var x in Query("SELECT Index,SettingID,Description,IPEnabled,DHCPEnabled,IPAddress,IPSubnet,DefaultIPGateway,DNSServerSearchOrder FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled=True")) { list.Add(new NetworkInfo { Id=S(x["SettingID"]), Nombre=S(x["Description"]), Indice=Convert.ToUInt32(x["Index"]), DHCP=x["DHCPEnabled"] != null && Convert.ToBoolean(x["DHCPEnabled"]), IP=A(x["IPAddress"]), Mascara=A(x["IPSubnet"]), PuertaEnlace=A(x["DefaultIPGateway"]), DNS=A(x["DNSServerSearchOrder"]) }); } return list; }
  public static Report Collect() {
   var r=new Report { Version=1, Resources=new List<Resource>(), Fecha=DateTime.Now.ToString("s"), Equipo=Environment.MachineName, Usuario=Environment.UserName, Escritorio=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Red=new List<NetworkInfo>(), Programas=new List<string>(), Compartidas=new List<string>(), Conexiones=new List<string>(), Notas=new List<string>() };
   try { foreach(var x in Query("SELECT Caption,Version,OSArchitecture FROM Win32_OperatingSystem")) r.Windows=S(x["Caption"])+" ("+S(x["Version"])+", "+S(x["OSArchitecture"])+")"; } catch(Exception e) { r.Notas.Add("Windows: "+e.Message); }
   try { foreach(var x in Query("SELECT Domain,PartOfDomain FROM Win32_ComputerSystem")) { r.GrupoODominio=S(x["Domain"]); r.EnDominio=Convert.ToBoolean(x["PartOfDomain"]); } } catch(Exception e) { r.Notas.Add("Grupo o dominio: "+e.Message); }
   try { r.Red=Networks(); } catch(Exception e) { r.Notas.Add("Red: "+e.Message); }
   foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32}) try { using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view)) ReadPrograms(root,r.Programas); } catch(Exception e) { r.Notas.Add("Programas ("+view+"): "+e.Message); }
   try { using(var root=RegistryKey.OpenBaseKey(RegistryHive.CurrentUser,RegistryView.Default)) ReadPrograms(root,r.Programas); } catch(Exception e) { r.Notas.Add("Programas del usuario: "+e.Message); }
   r.Programas=r.Programas.Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(x=>x).ToList();
   try { foreach(var x in Query("SELECT Name,Path,Description FROM Win32_Share WHERE Type=0")) { string n=S(x["Name"]); if(!n.EndsWith("$")) { r.Compartidas.Add(n+" → "+S(x["Path"])); Migration.Folder(r,n,S(x["Path"])); } } } catch(Exception e) { r.Notas.Add("Carpetas compartidas: "+e.Message); }
   try { foreach(var x in Query("SELECT LocalName,RemoteName,ConnectionState FROM Win32_NetworkConnection")) { string remote=S(x["RemoteName"]); if(remote.StartsWith(@"\\")) { Migration.Connection(r,S(x["LocalName"]),remote); r.Conexiones.Add(S(x["LocalName"])+" → "+remote+" ("+S(x["ConnectionState"])+")"); } } } catch(Exception e) { r.Notas.Add("Conexiones: "+e.Message); }
   try { using(var key=Registry.CurrentUser.OpenSubKey(@"Network")) if(key!=null) foreach(string letter in key.GetSubKeyNames()) using(var drive=key.OpenSubKey(letter)) { string path=S(drive.GetValue("RemotePath")); if(path.StartsWith(@"\\")) { Migration.Connection(r,letter+":",path); r.Conexiones.Add(letter+": → "+path+" (unidad guardada)"); } } } catch(Exception e) { r.Notas.Add("Unidades guardadas: "+e.Message); }
   r.Conexiones=r.Conexiones.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
   Migration.Printers(r);
   r.DesktopMoved=!String.IsNullOrEmpty(r.Escritorio)&&!String.Equals(r.Escritorio,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Desktop"),StringComparison.OrdinalIgnoreCase);
   string one=Environment.GetEnvironmentVariable("OneDrive"); r.Sincronizacion=String.IsNullOrEmpty(one)?"No se ha detectado una carpeta OneDrive mediante el entorno. Esto no descarta otros servicios ni la copia de seguridad de OneDrive.":"Carpeta OneDrive detectada: "+one+". "+(r.Escritorio.StartsWith(one.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)?"La ruta del escritorio está dentro de OneDrive.":"El escritorio no está dentro de esta ruta detectada.")+" Comprueba el estado de sincronización en la aplicación del servicio.";
   return r;
  }
  public static List<string> Programs(){
   var list=new List<string>();
   foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
    using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view)) ReadPrograms(root,list);
   using(var root=RegistryKey.OpenBaseKey(RegistryHive.CurrentUser,RegistryView.Default)) ReadPrograms(root,list);
   return list;
  }
  static void ReadPrograms(RegistryKey root,List<string> list) { using(var key=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")) { if(key==null)return; foreach(string n in key.GetSubKeyNames()) try { using(var p=key.OpenSubKey(n)) { if(p==null) continue; string name=S(p.GetValue("DisplayName")); if(String.IsNullOrWhiteSpace(name) || S(p.GetValue("SystemComponent"))=="1") continue; string ver=S(p.GetValue("DisplayVersion")); list.Add(name+(ver==""?"":" — "+ver)); } } catch {} } }
  public static string Json(Report r) { return js.Serialize(r); }
  public static Report Load(string file) { if(new FileInfo(file).Length>20000000) throw new Exception("El archivo es demasiado grande."); var r=js.Deserialize<Report>(File.ReadAllText(file,Encoding.UTF8)); if(r==null || r.Version!=1 || r.Red==null || r.Programas==null || r.Compartidas==null || r.Conexiones==null || r.Notas==null) throw new Exception("Informe no válido o versión no compatible."); Migration.Legacy(r); if(r.Resources.Any(x=>x==null||x.Kind==null)) throw new Exception("Recursos no válidos."); return r; }
  static string Join(string[] v) { return v==null?"":String.Join(", ",v); }
  public static string Text(Report r) { var b=new StringBuilder(); b.AppendLine("WINTRANS — INFORME DE MIGRACIÓN\r\nFecha: "+r.Fecha+"\r\nEquipo: "+r.Equipo+"\r\nUsuario: "+r.Usuario+"\r\nWindows: "+r.Windows+"\r\n"+(r.EnDominio?"Dominio: ":"Grupo de trabajo: ")+r.GrupoODominio+"\r\nEscritorio: "+Migration.Desktop(r)+"\r\nSincronización: "+r.Sincronizacion); b.AppendLine("\r\nADAPTADORES DE RED"); foreach(var n in r.Red) { if(n==null) continue; b.AppendLine("\r\n"+n.Nombre+" — "+(n.DHCP?"DHCP":"Configuración manual o no determinada")+"\r\n  IP: "+Join(n.IP)+"\r\n  Máscara: "+Join(n.Mascara)+"\r\n  Puerta de enlace: "+Join(n.PuertaEnlace)+"\r\n  DNS: "+Join(n.DNS)); } b.AppendLine("\r\nIMPRESORAS DE RED\r\n"+Migration.PrinterText(r)); b.AppendLine("\r\nPROGRAMAS DETECTADOS\r\n"+String.Join("\r\n",r.Programas.ToArray())); b.AppendLine("\r\nCARPETAS COMPARTIDAS EN EL EQUIPO ORIGINAL\r\n"+String.Join("\r\n",r.Compartidas.ToArray())); b.AppendLine("\r\nCONEXIONES Y UNIDADES DE RED DETECTADAS\r\n"+String.Join("\r\n",r.Conexiones.ToArray())); b.AppendLine("\r\nAVISOS DE RECOPILACIÓN\r\n"+String.Join("\r\n",r.Notas.ToArray())); b.AppendLine("\r\nPENDIENTE: revisa archivos y copias de seguridad; instala los programas de nuevo; inicia sesión en los servicios y comprueba su sincronización; revisa las tareas de restauración. Las conexiones pueden requerir credenciales y acceso a la red. No se copian archivos, cuentas, contraseñas, claves ni permisos NTFS."); return b.ToString(); }
  public static bool Admin() { using(var id=WindowsIdentity.GetCurrent()) return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); }
  public static string Invoke(uint index,string method, string[] first, string[] second) { using(var obj=new ManagementObject("Win32_NetworkAdapterConfiguration.Index="+index)) using(var input=obj.GetMethodParameters(method)) { if(method=="EnableStatic") { input["IPAddress"]=first; input["SubnetMask"]=second; } else if(method=="SetGateways") { input["DefaultIPGateway"]=first; input["GatewayCostMetric"]=first==null?null:new ushort[]{1}; } else if(method=="SetDNSServerSearchOrder") input["DNSServerSearchOrder"]=first; using(var result=obj.InvokeMethod(method,input,null)) { uint code=Convert.ToUInt32(result["ReturnValue"]); if(code!=0 && code!=1) throw new Exception(method+": Windows devolvió el código "+code+". Los pasos anteriores podrían haberse aplicado."); return code==1?" (Windows solicita reiniciar)":""; } } }
  public static string Workgroup(string name) { foreach(var computer in Query("SELECT * FROM Win32_ComputerSystem")) { if(Convert.ToBoolean(computer["PartOfDomain"])) throw new Exception("Este equipo pertenece a un dominio. WinTrans no lo sacará del dominio."); using(var input=computer.GetMethodParameters("JoinDomainOrWorkgroup")) { input["Name"]=name; input["FJoinOptions"]=(uint)0; using(var result=computer.InvokeMethod("JoinDomainOrWorkgroup",input,null)) { uint code=Convert.ToUInt32(result["ReturnValue"]); if(code!=0) throw new Exception("Windows devolvió el código "+code+" al cambiar el grupo de trabajo."); return "Grupo de trabajo cambiado. Reinicia Windows."; } } } throw new Exception("No se encontró la configuración del equipo."); }
 }
 class FormMain:Form {
  Report report; Button save,apply,restore; Label status=new Label(), details=new Label(); bool local; TextBox output=new TextBox(); ComboBox adapters=new ComboBox(); CheckBox changeNet=new CheckBox(),changeGroup=new CheckBox(); RadioButton dhcp=new RadioButton(),fixedIp=new RadioButton(); TextBox ip=new TextBox(),mask=new TextBox(),gateway=new TextBox(),dns=new TextBox(),group=new TextBox(); List<NetworkInfo> current=new List<NetworkInfo>();
  Panel home=new Panel(), results=new Panel(), applyTab=new Panel();
  FlowLayoutPanel menu=new FlowLayoutPanel();
  Label title=new Label();
  Color blue=Color.FromArgb(15,79,201);
  Button Button(string text, EventHandler action) {
   var b=new Button{Text=text,AutoSize=true,Margin=new Padding(4),Padding=new Padding(10,5,10,5),
    FlatStyle=FlatStyle.Flat,BackColor=Color.White,ForeColor=blue,Cursor=Cursors.Hand};
   b.FlatAppearance.BorderColor=Color.FromArgb(200,215,235);
   b.Click+=action;
   return b;
  }
  Button Primary(string text,EventHandler action){
   var b=Button(text,action);
   b.BackColor=blue; b.ForeColor=Color.White; b.FlatAppearance.BorderSize=0;
   return b;
  }
  Label Heading(string text){
   return new Label{Text=text,AutoSize=true,Font=new Font("Segoe UI",17,FontStyle.Bold),Margin=new Padding(4,8,4,10)};
  }
  void Page(Panel page){
   foreach(var panel in new[]{home,results,applyTab}) panel.Visible=panel==page;
   page.BringToFront();
   if(page==applyTab) RefreshAdapters();
  }
  bool fromReport;
  void Configure(){
   fromReport=results.Visible;
   if(!fromReport){group.Clear(); ip.Clear(); mask.Clear(); gateway.Clear(); dns.Clear(); dhcp.Checked=true;}
   else group.Text=report.EnDominio?"":report.GrupoODominio;
   changeNet.Checked=changeGroup.Checked=false;
   Page(applyTab);
  }
  public FormMain() {
   Text="WinTrans  ·  "+Environment.MachineName;
   Font=new Font("Segoe UI",10); ForeColor=Color.FromArgb(22,42,76);
   BackColor=Color.FromArgb(244,248,253);
   Width=980; Height=720; MinimumSize=new Size(780,600); StartPosition=FormStartPosition.CenterScreen;
   Icon=System.Drawing.Icon.ExtractAssociatedIcon(typeof(FormMain).Assembly.Location);
   var header=new PictureBox{Dock=DockStyle.Top,Height=68,BackColor=Color.White,SizeMode=PictureBoxSizeMode.Zoom};
   using(var stream=typeof(FormMain).Assembly.GetManifestResourceStream("Logo.png"))
   using(var image=Image.FromStream(stream)) header.Image=new Bitmap(image);
   header.Disposed+=(s,e)=>header.Image.Dispose();
   var body=new Panel{Dock=DockStyle.Fill};
   Controls.Add(body); Controls.Add(header);
   foreach(var page in new[]{home,results,applyTab}){
    page.Dock=DockStyle.Fill; page.Padding=new Padding(20,12,20,20); body.Controls.Add(page);
   }
   var choices=new FlowLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,FlowDirection=FlowDirection.TopDown,WrapContents=false};
   home.AutoScroll=true; home.Controls.Add(choices);
   EventHandler center=(s,e)=>choices.Location=new Point(Math.Max(20,(home.ClientSize.Width-choices.Width)/2),Math.Max(12,(home.ClientSize.Height-choices.Height)/2-12));
   home.Resize+=center; choices.SizeChanged+=center;
   choices.Controls.Add(Heading("¿Qué quieres hacer?"));
   var analyze=Primary("Analizar este equipo",(s,e)=>Analyze());
   var open=Button("Abrir informe y restaurar configuración",(s,e)=>Open());
   var configure=Button("Configurar este equipo",(s,e)=>Configure());
   var hints=new[]{"Empieza aquí para ver la red, las carpetas y los programas de este PC.",
    "Consulta el informe del PC anterior y elige qué restaurar.",
    "Cambia la IP, los DNS o el grupo de trabajo. Requiere administrador."};
   int i=0;
   foreach(var b in new[]{analyze,open,configure}){
    b.MinimumSize=new Size(522,46); b.Font=new Font(Font,FontStyle.Bold);
    choices.Controls.Add(b);
    choices.Controls.Add(new Label{Text=hints[i++],AutoSize=true,MaximumSize=new Size(520,0),Margin=new Padding(6,2,4,18)});
   }
   choices.Controls.Add(new Label{AutoSize=true,Text="Analizar o abrir un informe no cambia ajustes ni copia archivos.",ForeColor=Color.SlateGray});
   var bar=new FlowLayoutPanel{Dock=DockStyle.Top,Height=54,WrapContents=false,AutoScroll=true};
   bar.Controls.Add(Button("‹  Inicio",(s,e)=>Page(home)));
   save=Primary("Guardar informe…",(s,e)=>Save()); bar.Controls.Add(save);
   restore=Primary("Restaurar configuración…",(s,e)=>Migration.Show(this,report)); bar.Controls.Add(restore);
   bar.Controls.Add(Button("IP y grupo de trabajo",(s,e)=>Configure()));
   status.Dock=DockStyle.Top; status.Height=62; status.Padding=new Padding(5,2,0,0);
   menu.Dock=DockStyle.Left; menu.Width=224; menu.AutoScroll=true;
   menu.FlowDirection=FlowDirection.TopDown; menu.WrapContents=false;
   output.Multiline=true; output.ReadOnly=true; output.ScrollBars=ScrollBars.Vertical;
   output.Dock=DockStyle.Fill; output.Font=new Font("Segoe UI",11);
   output.BorderStyle=BorderStyle.None; output.BackColor=Color.White; output.ForeColor=ForeColor;
   var card=new Panel{Dock=DockStyle.Fill,BackColor=Color.White,Padding=new Padding(18)};
   title.Dock=DockStyle.Top; title.Height=40; title.Font=new Font("Segoe UI",14,FontStyle.Bold);
   card.Controls.Add(output); card.Controls.Add(title);
   results.Controls.Add(card); results.Controls.Add(menu); results.Controls.Add(status); results.Controls.Add(bar);
   Page(home);
   var p=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(12)}; applyTab.Controls.Add(p);
   p.Controls.Add(Button("‹  Volver",(s,e)=>Page(fromReport?results:home)));
   p.Controls.Add(Heading("Configurar este equipo"));
   p.Controls.Add(new Label{Text="Destino: "+Environment.MachineName+"   ·   "+(Data.Admin()?"Administrador":"Para aplicar, abre WinTrans como administrador.")+"",AutoSize=true});
   changeNet.Text="Modificar configuración IPv4 y DNS"; changeNet.AutoSize=true;p.Controls.Add(changeNet);
   var line=new FlowLayoutPanel{AutoSize=true}; line.Controls.Add(new Label{Text="Adaptador de este equipo:",AutoSize=true,Margin=new Padding(3,8,3,3)}); adapters.Width=310; adapters.DropDownStyle=ComboBoxStyle.DropDownList; line.Controls.Add(adapters); line.Controls.Add(Button("Actualizar adaptadores",(s,e)=>RefreshAdapters())); p.Controls.Add(line);
   details.AutoSize=true; details.MaximumSize=new Size(680,0); details.Margin=new Padding(6); p.Controls.Add(details);
   adapters.SelectedIndexChanged+=(s,e)=>Describe();
   var radios=new FlowLayoutPanel{AutoSize=true}; dhcp.Text="DHCP automático (IP y DNS)"; dhcp.AutoSize=true; dhcp.Checked=true; fixedIp.Text="IP fija (introducir manualmente)"; fixedIp.AutoSize=true; radios.Controls.Add(dhcp);radios.Controls.Add(fixedIp);p.Controls.Add(radios);
   var fields=new FlowLayoutPanel{AutoSize=true,FlowDirection=FlowDirection.TopDown,WrapContents=false}; p.Controls.Add(fields); fields.Controls.Add(Field("Dirección IPv4:",ip)); fields.Controls.Add(Field("Máscara de subred:",mask));fields.Controls.Add(Field("Puerta de enlace (opcional):",gateway));fields.Controls.Add(Field("DNS separados por comas:",dns));
   fields.Controls.Add(new Label{Text="La IP del informe nunca se rellena automáticamente. Comprueba que la nueva dirección esté libre.",AutoSize=true});
   changeGroup.Text="Cambiar grupo de trabajo";changeGroup.AutoSize=true;p.Controls.Add(changeGroup);p.Controls.Add(Field("Grupo de trabajo:",group));
   p.Controls.Add(new Label{Text="Requiere administrador. Cambiar el grupo requiere reiniciar. No se modifica la pertenencia a dominios.",AutoSize=true});
   apply=Primary("Revisar cambios…",(s,e)=>Apply()); p.Controls.Add(apply);
   EventHandler update=(s,e)=>{
    line.Visible=changeNet.Checked;
    details.Visible=changeNet.Checked;
    radios.Visible=changeNet.Checked;
    fields.Visible=changeNet.Checked && fixedIp.Checked;
    group.Parent.Visible=changeGroup.Checked;
    apply.Visible=changeGroup.Checked || changeNet.Checked;
   };
   changeGroup.CheckedChanged+=update; changeNet.CheckedChanged+=update; fixedIp.CheckedChanged+=update;
   update(null,EventArgs.Empty);

   p.Controls.Add(new Label{Text="Solo se aplicarán los cambios que confirmes.",AutoSize=true,Margin=new Padding(3,12,3,3)});
  }
  FlowLayoutPanel Field(string title,TextBox box) { var f=new FlowLayoutPanel{AutoSize=true}; f.Controls.Add(new Label{Text=title,Width=205,Margin=new Padding(3,7,3,3)}); box.Width=370; f.Controls.Add(box); return f; }
  void Error(Exception e) { MessageBox.Show(this,e.Message,"WinTrans",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
  void Section(string name,string heading,string body){
   var b=Button(name,(s,e)=>{
    foreach(Control item in menu.Controls){
     item.BackColor=item==s?blue:Color.White;
     item.ForeColor=item==s?Color.White:blue;
    }
    title.Text=heading; output.Text=body; output.Select(0,0); output.ScrollToCaret();
   });
   b.TextAlign=ContentAlignment.MiddleLeft; b.MinimumSize=new Size(194,40);
   menu.Controls.Add(b);
  }
  string Entries(List<string> items,string empty){
   return items.Count==0?empty:String.Join("\r\n",items);
  }
  void ShowReport(){
   status.Text=(local?"Análisis de ":"Informe de ")+report.Equipo+"   ·   "+(report.Fecha??"").Replace("T"," ")+"   ·   Avisos: "+report.Notas.Count+"\r\n"+
    (local?"Guarda el informe en un USB para consultarlo en otro PC. No se copian archivos ni permisos.":"Pulsa «Restaurar configuración» para elegir qué recuperar en este PC.");
   restore.Visible=!local;
   save.BackColor=local?blue:Color.White; save.ForeColor=local?Color.White:blue;
   save.Text=local?"Guardar informe…":"Guardar una copia…";
   while(menu.Controls.Count>0) menu.Controls[0].Dispose();
   string nas=Entries(report.Conexiones,"No se detectaron conexiones de red para este usuario.");
   string shares=Entries(report.Compartidas,"No se detectaron carpetas compartidas visibles.");
   string desktop=Migration.Desktop(report);
   string summary=(report.Notas.Count>0?"Hay avisos de recopilación. Consulta «Avisos» antes de continuar.\r\n\r\n":"")+
    "NAS Y SERVIDORES\r\n"+nas+"\r\n\r\nCARPETAS QUE COMPARTE ESTE PC\r\n"+shares+
    "\r\n\r\nESCRITORIO\r\n"+desktop+"\r\n\r\n"+report.Windows+"\r\nUsuario: "+report.Usuario+
    "\r\n"+(report.EnDominio?"Dominio: ":"Grupo de trabajo: ")+report.GrupoODominio;
   Section("Resumen","Resumen del equipo",summary);
   Section("NAS y servidores","Conexiones de red",nas+"\r\n\r\nSe muestran las conexiones detectadas y las unidades guardadas del usuario. Para comprobar el acceso, abre la ruta en el Explorador de archivos.");
   Section("Carpetas compartidas","Carpetas compartidas",shares+"\r\n\r\nCompara las rutas con la ubicación del escritorio. Las carpetas ocultas no se incluyen. Revisa los permisos SMB antes de confirmar.");
   Section("Impresoras","Impresoras de red",Migration.PrinterText(report));
   Section("Escritorio","Ubicación del escritorio",desktop+"\r\n\r\n"+report.Sincronizacion);
   Section("Red ("+report.Red.Count+")","Adaptadores de red",Entries(report.Red.Where(n=>n!=null).Select(n=>n.Nombre+"\r\n"+DescribeNetwork(n)+"\r\n").ToList(),"Sin adaptadores detectados."));
   Section("Programas ("+report.Programas.Count+")","Programas detectados",Entries(report.Programas,"Sin programas detectados."));
   if(report.Notas.Count>0) Section("Avisos ("+report.Notas.Count+")","Avisos de recopilación",String.Join("\r\n\r\n",report.Notas));
   Page(results);
   ((Button)menu.Controls[0]).PerformClick();
   ip.Clear(); mask.Clear(); gateway.Clear(); dns.Clear(); dhcp.Checked=true; group.Text=report.EnDominio?"":report.GrupoODominio; changeNet.Checked=false;changeGroup.Checked=false; }
  void Analyze() { try { Cursor=Cursors.WaitCursor; report=Data.Collect(); local=true; ShowReport(); } catch(Exception e){Error(e);} finally {Cursor=Cursors.Default;} }
  void Open() { using(var d=new OpenFileDialog{Filter="Informe WinTrans (*.json)|*.json",Title="Abrir informe WinTrans"}) if(d.ShowDialog()==DialogResult.OK) try { report=Data.Load(d.FileName); local=false; ShowReport(); } catch(Exception e){Error(e);} }
  void Save() { if(report==null) { Error(new Exception("Primero analiza un equipo o abre un informe.")); return; } using(var d=new SaveFileDialog{Filter="Informe WinTrans (*.json)|*.json",FileName="Informe-WinTrans.json",OverwritePrompt=true}) if(d.ShowDialog()==DialogResult.OK) try { string txt=Path.ChangeExtension(d.FileName,".txt"); if(File.Exists(txt) && MessageBox.Show(this,"También se reemplazará el archivo de texto:\n"+txt+"\n¿Continuar?","Confirmar",MessageBoxButtons.YesNo)!=DialogResult.Yes)return; File.WriteAllText(d.FileName,Data.Json(report),new UTF8Encoding(false)); File.WriteAllText(txt,Data.Text(report),new UTF8Encoding(true)); MessageBox.Show(this,"Guardados:\n"+d.FileName+"\n"+txt+"\n\nEl JSON se carga en WinTrans. El TXT se puede abrir con el Bloc de notas."); } catch(Exception e){Error(e);} }
  static string DescribeNetwork(NetworkInfo n) {
   return (n.DHCP?"DHCP":"Manual o desconocido")+" · IP: "+String.Join(", ",n.IP??new string[0])+"\r\nMáscara: "+String.Join(", ",n.Mascara??new string[0])+" · Puerta: "+String.Join(", ",n.PuertaEnlace??new string[0])+"\r\nDNS: "+String.Join(", ",n.DNS??new string[0]);
  }
  void Describe(){
   details.Text=adapters.SelectedIndex<0?"Selecciona el adaptador que quieres modificar.":DescribeNetwork(current[adapters.SelectedIndex]);
  }
  void RefreshAdapters() {
   adapters.Items.Clear(); details.Text="No hay adaptadores disponibles.";
   try {
    current=Data.Networks();
    foreach(var n in current) adapters.Items.Add(n.Nombre+" (#"+n.Indice+") "+n.IP.FirstOrDefault(IPv4));
    if(current.Count==1) adapters.SelectedIndex=0;
    else if(current.Count>1) Describe();
   } catch(Exception e){Error(e);}
  }
  static bool IPv4(string s) { IPAddress a; return IPAddress.TryParse(s,out a) && a.ToString()==s && a.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork; }
  static bool Mask(string s) { IPAddress a; if(!IPv4(s)||!IPAddress.TryParse(s,out a)||a.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork)return false; var b=a.GetAddressBytes(); uint n=((uint)b[0]<<24)|((uint)b[1]<<16)|((uint)b[2]<<8)|b[3]; uint inv=~n; return n!=0 && n!=UInt32.MaxValue && (inv & (inv+1))==0; }
  void Apply() { bool started=false; try {  if(!changeNet.Checked&&!changeGroup.Checked)throw new Exception("Selecciona al menos una opción."); if(!Data.Admin())throw new Exception("Para aplicar cambios, cierra WinTrans y ábrelo con clic derecho → Ejecutar como administrador. No se han aplicado cambios."); string[] dnsList=dns.Text.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim()).ToArray(); NetworkInfo chosen=null; if(changeNet.Checked) { if(adapters.SelectedIndex<0) throw new Exception("Selecciona un adaptador de red."); chosen=current[adapters.SelectedIndex]; if(fixedIp.Checked && (!IPv4(ip.Text.Trim())||!Mask(mask.Text.Trim())||(!String.IsNullOrWhiteSpace(gateway.Text)&&!IPv4(gateway.Text.Trim()))||dnsList.Length==0||dnsList.Any(x=>!IPv4(x)))) throw new Exception("Revisa IPv4, máscara y puerta de enlace. Introduce al menos un DNS IPv4 válido, separado por comas."); }
   if(changeNet.Checked && !Data.Networks().Any(n=>n.Indice==chosen.Indice && n.Nombre==chosen.Nombre)) throw new Exception("El adaptador ha cambiado. Actualiza la lista y vuelve a seleccionarlo."); if(changeGroup.Checked) foreach(var computer in new ManagementObjectSearcher("SELECT PartOfDomain FROM Win32_ComputerSystem").Get()) if(Convert.ToBoolean(computer["PartOfDomain"])) throw new Exception("Este equipo pertenece a un dominio. WinTrans no lo sacará del dominio ni aplicará los cambios seleccionados."); string g=group.Text.Trim(); if(changeGroup.Checked && (g.Length<1 || g.Length>15 || g.Any(c=>!(Char.IsLetterOrDigit(c)||c=='-')))) throw new Exception("Introduce un nombre de 1 a 15 letras, números o guiones.");
   string summary="Destino: "+Environment.MachineName+"\n\n"; if(changeNet.Checked) summary+="Adaptador: "+chosen.Nombre+" (#"+chosen.Indice+")\nActual: "+DescribeNetwork(chosen)+"\n\nNueva configuración: "+(dhcp.Checked?"IPv4 y DNS automáticos por DHCP":"IPv4: "+ip.Text+"\nMáscara: "+mask.Text+"\nPuerta de enlace: "+(gateway.Text.Trim()==""?"ninguna":gateway.Text)+"\nDNS: "+String.Join(", ",dnsList))+"\n\nLa conexión de red puede interrumpirse. Los pasos se aplican por separado y podrían quedar parcialmente aplicados si Windows devuelve un error.\n\n"; if(changeGroup.Checked)summary+="Grupo de trabajo: "+g+". Se necesita reiniciar.\n\n"; summary+="¿Deseas continuar?"; if(MessageBox.Show(this,summary,"Confirmar cambios",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
   started=true; var result=new StringBuilder(); if(changeNet.Checked) { uint idx=chosen.Indice;
    if(String.IsNullOrEmpty(chosen.Id)||!Data.Networks().Any(n=>n.Indice==idx && n.Id==chosen.Id))
     throw new Exception("Ha cambiado el adaptador. Vuelve a seleccionarlo.");
     if(dhcp.Checked) { result.AppendLine("DHCP"+Data.Invoke(idx,"EnableDHCP",null,null)); result.AppendLine("DNS automático"+Data.Invoke(idx,"SetDNSServerSearchOrder",null,null)); } else { result.AppendLine("IP y máscara"+Data.Invoke(idx,"EnableStatic",new[]{ip.Text.Trim()},new[]{mask.Text.Trim()})); result.AppendLine("Puerta de enlace"+Data.Invoke(idx,"SetGateways",String.IsNullOrWhiteSpace(gateway.Text)?null:new[]{gateway.Text.Trim()},null)); result.AppendLine("DNS"+Data.Invoke(idx,"SetDNSServerSearchOrder",dnsList,null)); } } if(changeGroup.Checked)result.AppendLine(Data.Workgroup(g)); if(changeNet.Checked){
    var actual=Data.Networks().FirstOrDefault(n=>n.Id==chosen.Id);
    result.AppendLine("\nLectura de Windows:");
    if(actual==null) result.AppendLine("Adaptador no disponible. Verifica los cambios en Windows.");
    else {
     result.AppendLine(DescribeNetwork(actual));
     var routes=actual.PuertaEnlace.Where(IPv4);
     if(dhcp.Checked) result.AppendLine(actual.DHCP?"DHCP activo. Comprueba la concesión y los DNS automáticos en Windows.":"DHCP aún sin confirmar.");
     else {
      int pos=Array.IndexOf(actual.IP,ip.Text.Trim());
      bool ok=!actual.DHCP && pos>=0 && pos<actual.Mascara.Length && actual.Mascara[pos]==mask.Text.Trim()
       && routes.SequenceEqual(String.IsNullOrWhiteSpace(gateway.Text)?new string[0]:new[]{gateway.Text.Trim()})
       && actual.DNS.Where(IPv4).SequenceEqual(dnsList);
      result.AppendLine(ok?"Los valores IPv4 coinciden.":"Los valores aún no coinciden. Revisa la configuración en Windows.");
     }
    }
   }
   MessageBox.Show(this,result.ToString(),"Resultado de Windows");
  } catch(Exception e){ Error(started ? new Exception(e.Message+"\n\nPuede que algunos cambios anteriores ya se hayan aplicado. Comprueba la configuración de Windows antes de volver a intentarlo.") : e); } finally { if(started){ changeNet.Checked=changeGroup.Checked=false; RefreshAdapters(); if(local && fromReport) Analyze(); } } }
 }
 static class Program { [STAThread] static int Main(string[] args) { if(args.Contains("--selftest")) { try { Migration.Test(); var r=Data.Collect(); string f=Path.Combine(Path.GetTempPath(),"wintrans-selftest-"+Guid.NewGuid()+".json"); try { File.WriteAllText(f,Data.Json(r),Encoding.UTF8); var read=Data.Load(f); if(String.IsNullOrWhiteSpace(read.Windows)||read.Red.Count==0||read.Programas.Count==0) throw new Exception("Inventario incompleto: "+String.Join(", ",read.Notas)); if(read.Resources.Count!=r.Resources.Count||read.Equipo!=r.Equipo||read.Red.Count!=r.Red.Count||read.Programas.Count!=r.Programas.Count||!Data.Text(read).Contains("PROGRAMAS DETECTADOS")) throw new Exception("Los datos no coinciden."); Console.WriteLine("OK: recopilación, JSON y texto; adaptadores="+r.Red.Count+", programas="+r.Programas.Count+", avisos="+r.Notas.Count); foreach(var note in r.Notas) Console.WriteLine("Aviso: "+note); return 0; } finally { if(File.Exists(f))File.Delete(f); } } catch(Exception ex) { Console.Error.WriteLine(ex);return 1; } } Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new FormMain());return 0; } }
}
