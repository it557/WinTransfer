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
 public class Report { public int Version {get;set;} public string Fecha {get;set;} public string Equipo {get;set;} public string Usuario {get;set;} public string Windows {get;set;} public string GrupoODominio {get;set;} public bool EnDominio {get;set;} public string Escritorio {get;set;} public string Sincronizacion {get;set;} public List<NetworkInfo> Red {get;set;} public List<string> Programas {get;set;} public List<string> Compartidas {get;set;} public List<string> Conexiones {get;set;} public List<string> Notas {get;set;} }
 static class Data {
  static JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = 20000000, RecursionLimit = 50 };
  static string S(object v) { return v == null ? "" : Convert.ToString(v); }
  static string[] A(object v) { return v as string[] ?? new string[0]; }
  static IEnumerable<ManagementObject> Query(string q) { using(var search = new ManagementObjectSearcher(q)) using(var results = search.Get()) { var list = new List<ManagementObject>(); foreach(ManagementObject x in results) list.Add(x); return list; } }
  public static List<NetworkInfo> Networks() { var list = new List<NetworkInfo>(); foreach(var x in Query("SELECT Index,SettingID,Description,IPEnabled,DHCPEnabled,IPAddress,IPSubnet,DefaultIPGateway,DNSServerSearchOrder FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled=True")) { list.Add(new NetworkInfo { Id=S(x["SettingID"]), Nombre=S(x["Description"]), Indice=Convert.ToUInt32(x["Index"]), DHCP=x["DHCPEnabled"] != null && Convert.ToBoolean(x["DHCPEnabled"]), IP=A(x["IPAddress"]), Mascara=A(x["IPSubnet"]), PuertaEnlace=A(x["DefaultIPGateway"]), DNS=A(x["DNSServerSearchOrder"]) }); } return list; }
  public static Report Collect() {
   var r=new Report { Version=1, Fecha=DateTime.Now.ToString("s"), Equipo=Environment.MachineName, Usuario=Environment.UserName, Escritorio=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Red=new List<NetworkInfo>(), Programas=new List<string>(), Compartidas=new List<string>(), Conexiones=new List<string>(), Notas=new List<string>() };
   try { foreach(var x in Query("SELECT Caption,Version,OSArchitecture FROM Win32_OperatingSystem")) r.Windows=S(x["Caption"])+" ("+S(x["Version"])+", "+S(x["OSArchitecture"])+")"; } catch(Exception e) { r.Notas.Add("Windows: "+e.Message); }
   try { foreach(var x in Query("SELECT Domain,PartOfDomain FROM Win32_ComputerSystem")) { r.GrupoODominio=S(x["Domain"]); r.EnDominio=Convert.ToBoolean(x["PartOfDomain"]); } } catch(Exception e) { r.Notas.Add("Grupo o dominio: "+e.Message); }
   try { r.Red=Networks(); } catch(Exception e) { r.Notas.Add("Red: "+e.Message); }
   foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32}) try { using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view)) ReadPrograms(root,r.Programas); } catch(Exception e) { r.Notas.Add("Programas ("+view+"): "+e.Message); }
   try { using(var root=RegistryKey.OpenBaseKey(RegistryHive.CurrentUser,RegistryView.Default)) ReadPrograms(root,r.Programas); } catch(Exception e) { r.Notas.Add("Programas del usuario: "+e.Message); }
   r.Programas=r.Programas.Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(x=>x).ToList();
   try { foreach(var x in Query("SELECT Name,Path,Description FROM Win32_Share")) { string n=S(x["Name"]); if(!n.EndsWith("$")) r.Compartidas.Add(n+" → "+S(x["Path"])); } } catch(Exception e) { r.Notas.Add("Carpetas compartidas: "+e.Message); }
   try { foreach(var x in Query("SELECT LocalName,RemoteName,ConnectionState FROM Win32_NetworkConnection")) { string remote=S(x["RemoteName"]); if(remote.StartsWith(@"\\")) r.Conexiones.Add(S(x["LocalName"])+" → "+remote+" ("+S(x["ConnectionState"])+")"); } } catch(Exception e) { r.Notas.Add("Conexiones: "+e.Message); }
   try { using(var key=Registry.CurrentUser.OpenSubKey(@"Network")) if(key!=null) foreach(string letter in key.GetSubKeyNames()) using(var drive=key.OpenSubKey(letter)) { string path=S(drive.GetValue("RemotePath")); if(path.StartsWith(@"\\")) r.Conexiones.Add(letter+": → "+path+" (unidad guardada)"); } } catch(Exception e) { r.Notas.Add("Unidades guardadas: "+e.Message); }
   r.Conexiones=r.Conexiones.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
   string one=Environment.GetEnvironmentVariable("OneDrive"); r.Sincronizacion=String.IsNullOrEmpty(one)?"No se ha detectado una carpeta OneDrive mediante el entorno. Esto no descarta otros servicios ni la copia de seguridad de OneDrive.":"Carpeta OneDrive detectada: "+one+". "+(r.Escritorio.StartsWith(one.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)?"La ruta del escritorio está dentro de OneDrive.":"El escritorio no está dentro de esta ruta detectada.")+" Comprueba el estado de sincronización en la aplicación del servicio.";
   return r;
  }
  static void ReadPrograms(RegistryKey root,List<string> list) { using(var key=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")) { if(key==null)return; foreach(string n in key.GetSubKeyNames()) try { using(var p=key.OpenSubKey(n)) { if(p==null) continue; string name=S(p.GetValue("DisplayName")); if(String.IsNullOrWhiteSpace(name) || S(p.GetValue("SystemComponent"))=="1") continue; string ver=S(p.GetValue("DisplayVersion")); list.Add(name+(ver==""?"":" — "+ver)); } } catch {} } }
  public static string Json(Report r) { return js.Serialize(r); }
  public static Report Load(string file) { if(new FileInfo(file).Length>20000000) throw new Exception("El archivo es demasiado grande."); var r=js.Deserialize<Report>(File.ReadAllText(file,Encoding.UTF8)); if(r==null || r.Version!=1 || r.Red==null || r.Programas==null || r.Compartidas==null || r.Conexiones==null || r.Notas==null) throw new Exception("Informe no válido o versión no compatible."); return r; }
  static string Join(string[] v) { return v==null?"":String.Join(", ",v); }
  public static string Text(Report r) { var b=new StringBuilder(); b.AppendLine("WINTRANS — INFORME DE MIGRACIÓN\r\nFecha: "+r.Fecha+"\r\nEquipo: "+r.Equipo+"\r\nUsuario: "+r.Usuario+"\r\nWindows: "+r.Windows+"\r\n"+(r.EnDominio?"Dominio: ":"Grupo de trabajo: ")+r.GrupoODominio+"\r\nEscritorio: "+r.Escritorio+"\r\nSincronización: "+r.Sincronizacion); b.AppendLine("\r\nADAPTADORES DE RED"); foreach(var n in r.Red) { if(n==null) continue; b.AppendLine("\r\n"+n.Nombre+" — "+(n.DHCP?"DHCP":"Configuración manual o no determinada")+"\r\n  IP: "+Join(n.IP)+"\r\n  Máscara: "+Join(n.Mascara)+"\r\n  Puerta de enlace: "+Join(n.PuertaEnlace)+"\r\n  DNS: "+Join(n.DNS)); } b.AppendLine("\r\nPROGRAMAS DETECTADOS\r\n"+String.Join("\r\n",r.Programas.ToArray())); b.AppendLine("\r\nCARPETAS COMPARTIDAS EN EL EQUIPO ORIGINAL\r\n"+String.Join("\r\n",r.Compartidas.ToArray())); b.AppendLine("\r\nCONEXIONES Y UNIDADES DE RED DETECTADAS\r\n"+String.Join("\r\n",r.Conexiones.ToArray())); b.AppendLine("\r\nAVISOS DE RECOPILACIÓN\r\n"+String.Join("\r\n",r.Notas.ToArray())); b.AppendLine("\r\nPENDIENTE: revisa archivos y copias de seguridad; instala los programas de nuevo; inicia sesión en los servicios y comprueba su sincronización; vuelve a crear recursos compartidos y permisos. Las conexiones pueden requerir credenciales y acceso a la red. No se copian archivos, cuentas, contraseñas, claves ni permisos."); return b.ToString(); }
  public static bool Admin() { using(var id=WindowsIdentity.GetCurrent()) return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); }
  public static string Invoke(uint index,string method, string[] first, string[] second) { using(var obj=new ManagementObject("Win32_NetworkAdapterConfiguration.Index="+index)) using(var input=obj.GetMethodParameters(method)) { if(method=="EnableStatic") { input["IPAddress"]=first; input["SubnetMask"]=second; } else if(method=="SetGateways") { input["DefaultIPGateway"]=first; input["GatewayCostMetric"]=first==null?null:new ushort[]{1}; } else if(method=="SetDNSServerSearchOrder") input["DNSServerSearchOrder"]=first; using(var result=obj.InvokeMethod(method,input,null)) { uint code=Convert.ToUInt32(result["ReturnValue"]); if(code!=0 && code!=1) throw new Exception(method+": Windows devolvió el código "+code+". Los pasos anteriores podrían haberse aplicado."); return code==1?" (Windows solicita reiniciar)":""; } } }
  public static string Workgroup(string name) { foreach(var computer in Query("SELECT * FROM Win32_ComputerSystem")) { if(Convert.ToBoolean(computer["PartOfDomain"])) throw new Exception("Este equipo pertenece a un dominio. WinTrans no lo sacará del dominio."); using(var input=computer.GetMethodParameters("JoinDomainOrWorkgroup")) { input["Name"]=name; input["FJoinOptions"]=(uint)0; using(var result=computer.InvokeMethod("JoinDomainOrWorkgroup",input,null)) { uint code=Convert.ToUInt32(result["ReturnValue"]); if(code!=0) throw new Exception("Windows devolvió el código "+code+" al cambiar el grupo de trabajo."); return "Grupo de trabajo cambiado. Reinicia Windows."; } } } throw new Exception("No se encontró la configuración del equipo."); }
 }
 class FormMain:Form {
  Report report; Button save,apply; Label status=new Label(), details=new Label(); bool local; TextBox output=new TextBox(); ComboBox adapters=new ComboBox(); CheckBox changeNet=new CheckBox(),changeGroup=new CheckBox(); RadioButton dhcp=new RadioButton(),fixedIp=new RadioButton(); TextBox ip=new TextBox(),mask=new TextBox(),gateway=new TextBox(),dns=new TextBox(),group=new TextBox(); List<NetworkInfo> current=new List<NetworkInfo>();
  Button Button(string text, EventHandler action) { var b=new Button{Text=text,AutoSize=true,Margin=new Padding(5)}; b.Click+=action; return b; }
  public FormMain() { Text="WinTrans — Windows · "+Environment.MachineName+""; Width=1050; Height=780; MinimumSize=new Size(780,600); StartPosition=FormStartPosition.CenterScreen;
   var tabs=new TabControl{Dock=DockStyle.Fill}; Controls.Add(tabs);
   Icon=System.Drawing.Icon.ExtractAssociatedIcon(typeof(FormMain).Assembly.Location);
   var header=new PictureBox{Dock=DockStyle.Top,Height=72,BackColor=Color.White,SizeMode=PictureBoxSizeMode.Zoom};
   using(var stream=typeof(FormMain).Assembly.GetManifestResourceStream("Logo.png"))
   using(var image=Image.FromStream(stream)) header.Image=new Bitmap(image);
   header.Disposed+=(s,e)=>header.Image.Dispose();
   Controls.Add(header);
   var reportTab=new TabPage("Analizar y guardar"); var applyTab=new TabPage("Configurar este equipo"); tabs.TabPages.Add(reportTab); tabs.TabPages.Add(applyTab);
   var bar=new FlowLayoutPanel{Dock=DockStyle.Top,Height=46,WrapContents=false}; bar.Controls.Add(Button("Analizar equipo",(s,e)=>Analyze())); bar.Controls.Add(Button("Abrir informe JSON",(s,e)=>Open())); save=Button("Guardar JSON y TXT",(s,e)=>Save()); save.Enabled=false; bar.Controls.Add(save); status.Dock=DockStyle.Top; status.Height=48; status.Padding=new Padding(8); status.BackColor=Color.AliceBlue; status.Text="Analiza este PC para ver su estado o abre un JSON para consultar otro equipo."; reportTab.Controls.Add(output); reportTab.Controls.Add(status); reportTab.Controls.Add(bar); output.Multiline=true; output.ReadOnly=true; output.ScrollBars=ScrollBars.Vertical; output.WordWrap=true; output.Dock=DockStyle.Fill; output.Font=new Font("Consolas",9); output.Text="Para cambiar la red o el grupo de trabajo, entra en «Configurar este equipo».\r\nPuedes hacerlo sin informe. El análisis solo lee datos y no copia archivos.";
   var p=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(12)}; applyTab.Controls.Add(p);
   p.Controls.Add(new Label{Text="Destino: "+Environment.MachineName+"   ·   "+(Data.Admin()?"Administrador":"Para aplicar, abre WinTrans como administrador.")+"",AutoSize=true});
   changeNet.Text="Modificar configuración IPv4 y DNS"; changeNet.AutoSize=true;p.Controls.Add(changeNet);
   var line=new FlowLayoutPanel{AutoSize=true}; line.Controls.Add(new Label{Text="Adaptador de este equipo:",AutoSize=true,Margin=new Padding(3,8,3,3)}); adapters.Width=480; adapters.DropDownStyle=ComboBoxStyle.DropDownList; line.Controls.Add(adapters); line.Controls.Add(Button("Actualizar adaptadores",(s,e)=>RefreshAdapters())); p.Controls.Add(line);
   details.AutoSize=true; details.MaximumSize=new Size(680,0); details.Margin=new Padding(6); p.Controls.Add(details);
   adapters.SelectedIndexChanged+=(s,e)=>Describe();
   var radios=new FlowLayoutPanel{AutoSize=true}; dhcp.Text="DHCP automático (IP y DNS)"; dhcp.AutoSize=true; dhcp.Checked=true; fixedIp.Text="IP fija (introducir manualmente)"; fixedIp.AutoSize=true; radios.Controls.Add(dhcp);radios.Controls.Add(fixedIp);p.Controls.Add(radios);
   var fields=new FlowLayoutPanel{AutoSize=true,FlowDirection=FlowDirection.TopDown,WrapContents=false}; p.Controls.Add(fields); fields.Controls.Add(Field("Dirección IPv4:",ip)); fields.Controls.Add(Field("Máscara de subred:",mask));fields.Controls.Add(Field("Puerta de enlace (opcional):",gateway));fields.Controls.Add(Field("DNS separados por comas:",dns));
   fields.Controls.Add(new Label{Text="La IP del informe nunca se rellena automáticamente. Comprueba que la nueva dirección esté libre.",AutoSize=true});
   changeGroup.Text="Cambiar grupo de trabajo";changeGroup.AutoSize=true;p.Controls.Add(changeGroup);p.Controls.Add(Field("Grupo de trabajo:",group));
   p.Controls.Add(new Label{Text="Requiere administrador. Cambiar el grupo requiere reiniciar. No se modifica la pertenencia a dominios.",AutoSize=true});
   apply=Button("Revisar cambios…",(s,e)=>Apply()); p.Controls.Add(apply);
   EventHandler update=(s,e)=>{
    line.Visible=details.Visible=radios.Visible=changeNet.Checked;
    fields.Visible=changeNet.Checked && fixedIp.Checked;
    group.Parent.Visible=changeGroup.Checked;
    apply.Enabled=changeGroup.Checked || changeNet.Checked;
   };
   changeGroup.CheckedChanged+=update; changeNet.CheckedChanged+=update; fixedIp.CheckedChanged+=update;
   update(null,EventArgs.Empty);
   tabs.Selected+=(s,e)=>{if(tabs.SelectedTab==applyTab) RefreshAdapters();};
   p.Controls.Add(new Label{Text="Para conexiones a servidores o NAS: abre la ruta en el Explorador de archivos o usa\n‘Conectar a unidad de red’. Windows solicitará las credenciales si son necesarias.\nConsulta el informe para reinstalar programas y volver a configurar la sincronización.",AutoSize=true,Margin=new Padding(3,15,3,3)});
  }
  FlowLayoutPanel Field(string title,TextBox box) { var f=new FlowLayoutPanel{AutoSize=true}; f.Controls.Add(new Label{Text=title,Width=205,Margin=new Padding(3,7,3,3)}); box.Width=370; f.Controls.Add(box); return f; }
  void Error(Exception e) { MessageBox.Show(this,e.Message,"WinTrans",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
  void ShowReport() { save.Enabled=true;
   status.Text=(local?"Análisis local · ":"Archivo · ")+report.Equipo+" · "+report.Fecha+"\r\n"+
    report.Red.Count+" adaptadores · "+report.Programas.Count+" programas · "+report.Conexiones.Count+" conexiones · "+report.Notas.Count+" avisos";
   output.Text=(report.Notas.Count==0?"":"AVISOS\r\n"+String.Join("\r\n",report.Notas)+"\r\n\r\n")+Data.Text(report);
   ip.Clear(); mask.Clear(); gateway.Clear(); dns.Clear(); dhcp.Checked=true; group.Text=report.EnDominio?"":report.GrupoODominio; changeNet.Checked=false;changeGroup.Checked=false; }
  void Analyze() { try { Cursor=Cursors.WaitCursor; report=Data.Collect(); local=true; ShowReport(); } catch(Exception e){Error(e);} finally {Cursor=Cursors.Default;} }
  void Open() { using(var d=new OpenFileDialog{Filter="Informe WinTrans (*.json)|*.json",Title="Abrir informe WinTrans"}) if(d.ShowDialog()==DialogResult.OK) try { report=Data.Load(d.FileName); local=false; ShowReport(); } catch(Exception e){Error(e);} }
  void Save() { if(report==null) { Error(new Exception("Primero analiza un equipo o abre un informe.")); return; } using(var d=new SaveFileDialog{Filter="Informe WinTrans (*.json)|*.json",FileName="Informe-WinTrans.json",OverwritePrompt=true}) if(d.ShowDialog()==DialogResult.OK) try { string txt=Path.ChangeExtension(d.FileName,".txt"); if(File.Exists(txt) && MessageBox.Show(this,"También se reemplazará el archivo de texto:\n"+txt+"\n¿Continuar?","Confirmar",MessageBoxButtons.YesNo)!=DialogResult.Yes)return; File.WriteAllText(d.FileName,Data.Json(report),new UTF8Encoding(false)); File.WriteAllText(txt,Data.Text(report),new UTF8Encoding(true)); MessageBox.Show(this,"Guardados:\n"+d.FileName+"\n"+txt+"\n\nEl JSON se carga en WinTrans. El TXT se puede abrir con el Bloc de notas."); } catch(Exception e){Error(e);} }
  static string DescribeNetwork(NetworkInfo n) {
   return (n.DHCP?"DHCP":"Manual o desconocido")+" · IP: "+String.Join(", ",n.IP)+"\r\nMáscara: "+String.Join(", ",n.Mascara)+" · Puerta: "+String.Join(", ",n.PuertaEnlace)+"\r\nDNS: "+String.Join(", ",n.DNS);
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
  } catch(Exception e){ Error(started ? new Exception(e.Message+"\n\nPuede que algunos cambios anteriores ya se hayan aplicado. Comprueba la configuración de Windows antes de volver a intentarlo.") : e); } finally { if(started){ changeNet.Checked=changeGroup.Checked=false; RefreshAdapters(); if(local) Analyze(); } } }
 }
 static class Program { [STAThread] static int Main(string[] args) { if(args.Contains("--selftest")) { try { var r=Data.Collect(); string f=Path.Combine(Path.GetTempPath(),"wintrans-selftest-"+Guid.NewGuid()+".json"); try { File.WriteAllText(f,Data.Json(r),Encoding.UTF8); var read=Data.Load(f); if(String.IsNullOrWhiteSpace(read.Windows)||read.Red.Count==0||read.Programas.Count==0) throw new Exception("Inventario incompleto: "+String.Join(", ",read.Notas)); if(read.Equipo!=r.Equipo||read.Red.Count!=r.Red.Count||read.Programas.Count!=r.Programas.Count||!Data.Text(read).Contains("PROGRAMAS DETECTADOS")) throw new Exception("Los datos no coinciden."); Console.WriteLine("OK: recopilación, JSON y texto; adaptadores="+r.Red.Count+", programas="+r.Programas.Count+", avisos="+r.Notas.Count); foreach(var note in r.Notas) Console.WriteLine("Aviso: "+note); return 0; } finally { if(File.Exists(f))File.Delete(f); } } catch(Exception ex) { Console.Error.WriteLine(ex);return 1; } } Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new FormMain());return 0; } }
}
