using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Management;
using System.Windows.Forms;
using System.Drawing;

namespace WinTrans {
 public class Resource {
  public string Kind {get;set;}
  public string Name {get;set;}
  public string Path {get;set;}
  public string Acl {get;set;}
  public string Driver {get;set;}
  public string Host {get;set;}
  public int Port {get;set;}
  public override string ToString(){
   return Kind+"  ·  "+Name+(String.IsNullOrEmpty(Path)?"":"   "+Path);
  }
 }

 static class Migration {
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
  struct Share {
   public string Name;
   public uint Type;
   public string Remark;
   public uint Permissions,Limit,Uses;
   public string Path,Password;
   public uint Reserved;
   public IntPtr Descriptor;
  }
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
  struct Network {
   public int Scope,Type,Display,Usage;
   public string Local,Remote,Comment,Provider;
  }
  [DllImport("netapi32.dll",CharSet=CharSet.Unicode)]
  static extern int NetShareGetInfo(string server,string name,int level,out IntPtr pointer);
  [DllImport("netapi32.dll",CharSet=CharSet.Unicode)]
  static extern int NetShareAdd(string server,int level,ref Share share,out uint error);
  [DllImport("netapi32.dll")] static extern int NetApiBufferFree(IntPtr pointer);
  [DllImport("advapi32.dll")] static extern int GetSecurityDescriptorLength(IntPtr descriptor);
  [DllImport("mpr.dll",CharSet=CharSet.Unicode)]
  static extern int WNetAddConnection3(IntPtr parent,ref Network resource,string password,string user,int flags);
  [DllImport("mpr.dll",CharSet=CharSet.Unicode)]
  static extern int WNetGetConnection(string local,StringBuilder remote,ref int length);
  [DllImport("winspool.drv",CharSet=CharSet.Unicode,SetLastError=true)]
  static extern bool AddPrinterConnection(string printer);

  static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
  static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
  static void Check(int code){if(code!=0) throw new Win32Exception(code);}
  static bool Clean(string value){
   return !String.IsNullOrWhiteSpace(value) && value.Length<=260 && value==value.Trim() &&
    !value.Any(c=>Char.IsControl(c)||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format);
  }
  static bool Server(string s){
   return Clean(s)&&Regex.IsMatch(s,@"\A[a-zA-Z0-9][a-zA-Z0-9_.-]*\z")&&!s.EndsWith(".")&&!s.Contains("..")&&!Same(s,"GLOBALROOT");
  }
  static bool Unc(string path){
   if(!Clean(path)||!path.StartsWith(@"\\"))return false;
   var parts=path.Substring(2).Split('\\');
   return parts.Length>=2 && Server(parts[0]) && parts.Skip(1).All(p=>Clean(p)&&!p.EndsWith(".")&&p.IndexOfAny(Path.GetInvalidFileNameChars())<0);
  }
  static bool Letter(string s){return String.IsNullOrEmpty(s)||Regex.IsMatch(s,@"\A[A-Za-z]:\z");}
  static bool Computer(string s){
   return Clean(s)&&Regex.IsMatch(s,@"\A[a-zA-Z0-9][a-zA-Z0-9-]{0,14}\z")&&!s.EndsWith("-")&&!s.All(Char.IsDigit);
  }
  public static void Connection(Report r,string letter,string path){
   if(r.Resources.Any(x=>x.Kind=="Red"&&Same(x.Name,letter)&&Same(x.Path,path)))return;
   r.Resources.Add(new Resource{Kind="Red",Name=letter,Path=path});
  }
  public static void Legacy(Report r){
   if(r.Resources!=null)return;
   r.Resources=new List<Resource>();
   foreach(var line in r.Conexiones){
    var match=Regex.Match(line??"", @"\A([a-zA-Z]:)? → (\\\\.+) \([^()]*\)\z");
    if(match.Success)Connection(r,match.Groups[1].Value,match.Groups[2].Value);
    else r.Notas.Add("Revisa manualmente: "+line);
   }
   foreach(var line in r.Compartidas){
    var parts=(line??"").Split(new[]{" → "},2,StringSplitOptions.None);
    if(parts.Length==2)r.Resources.Add(new Resource{Kind="Carpeta",Name=parts[0],Path=parts[1]});
   }
   r.Notas.Add("Informe anterior. Analiza de nuevo el PC de origen para incluir impresoras y permisos de red.");
  }
  static string ReadAcl(string name,out string path){
   IntPtr p;
   Check(NetShareGetInfo(null,name,502,out p));
   try{
    var share=(Share)Marshal.PtrToStructure(p,typeof(Share));
    path=share.Path;
    Require(share.Type==0 && share.Descriptor!=IntPtr.Zero,"Sin permisos de recurso compartido disponibles.");
    var bytes=new byte[GetSecurityDescriptorLength(share.Descriptor)];
    Marshal.Copy(share.Descriptor,bytes,0,bytes.Length);
    var sd=new RawSecurityDescriptor(bytes,0);
    Require(sd.DiscretionaryAcl!=null,"Sin lista de acceso.");
    return sd.GetSddlForm(AccessControlSections.Access);
   }finally{NetApiBufferFree(p);}
  }
  public static void Folder(Report r,string name,string path){
   var item=new Resource{Kind="Carpeta",Name=name,Path=path};
   r.Resources.Add(item);
   try{
    string actual;
    string acl=ReadAcl(name,out actual);
    Require(Same(actual,path),"La ruta ha cambiado.");
    item.Acl=acl;
   }catch(Exception e){r.Notas.Add(name+" · Permisos SMB: "+e.Message+" Revisa el origen como administrador.");}
  }
  static IEnumerable<ManagementObject> Query(string q){
   using(var search=new ManagementObjectSearcher(q))
   using(var result=search.Get())foreach(ManagementObject obj in result)using(obj)yield return obj;
  }
  public static void Printers(Report r){
   try{
    var ports=new Dictionary<string,Resource>(StringComparer.OrdinalIgnoreCase);
    foreach(var p in Query("SELECT Name,HostAddress,PortNumber,Protocol FROM Win32_TCPIPPrinterPort")){
     ports[Convert.ToString(p["Name"])]=new Resource{Host=Convert.ToString(p["HostAddress"]),Port=Convert.ToInt32(p["Protocol"])==1?Convert.ToInt32(p["PortNumber"]):0};
    }
    foreach(var p in Query("SELECT Name,Network,ServerName,ShareName,PortName,DriverName FROM Win32_Printer")){
     string name=Convert.ToString(p["Name"]),port=Convert.ToString(p["PortName"]);
     Resource tcp;
     if(ports.TryGetValue(port,out tcp)){
      r.Resources.Add(new Resource{Kind="Impresora IP",Name=name,Path=tcp.Host+":"+tcp.Port,Host=tcp.Host,Port=tcp.Port,Driver=Convert.ToString(p["DriverName"])});
     }else if(name.StartsWith(@"\\")||Convert.ToBoolean(p["Network"])||port.StartsWith("WSD-",StringComparison.OrdinalIgnoreCase)){
      string path=Unc(name)?name:Convert.ToString(p["ServerName"])+"\\"+Convert.ToString(p["ShareName"]);
      r.Resources.Add(new Resource{Kind="Impresora",Name=name,Path=Unc(path)?path:port});
     }
    }
   }catch(Exception e){r.Notas.Add("Impresoras: "+e.Message);}
  }
  public static string Desktop(Report r){
   string path=r.Escritorio;
   if(String.IsNullOrWhiteSpace(path))return "Ruta del escritorio desconocida.";
   var text=new StringBuilder(path);
   if(path.StartsWith(@"\\"))text.AppendLine().Append("Escritorio en red. Revisa la redirección de Windows o la directiva del dominio.");
   else if(r.DesktopMoved)
    text.AppendLine().Append("Ubicación personalizada o redirigida.");
   foreach(var x in r.Resources.Where(x=>x.Kind=="Carpeta"&&!String.IsNullOrWhiteSpace(x.Path))){
    var root=x.Path.TrimEnd('\\');
    if(Same(path.TrimEnd('\\'),root)||path.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))
     text.AppendLine().Append("Compartido mediante "+x.Name+" ("+x.Path+").");
   }
   return text.ToString();
  }
  public static string PrinterText(Report r){
   var rows=r.Resources.Where(x=>x.Kind.StartsWith("Impresora")).Select(x=>x.ToString()+" "+x.Driver).ToArray();
   return rows.Length==0?"No se detectaron impresoras de red.":String.Join("\r\n",rows);
  }
  public static string Permissions(Resource x){
   if(String.IsNullOrEmpty(x.Acl))return "Permisos no disponibles.";
   var rules=new List<string>();
   Descriptor(x,rules);
   return String.Join("; ",rules);
  }
  static RawSecurityDescriptor Descriptor(Resource x,List<string> rules){
   Require(Clean(x.Name)&&!x.Name.EndsWith("$")&&x.Name.Length<=80&&x.Name.IndexOfAny(Path.GetInvalidFileNameChars())<0,"Nombre de recurso incompatible.");
   Require(!String.IsNullOrEmpty(x.Acl)&&x.Acl.Length<8192,"Faltan permisos. Analiza de nuevo como administrador.");
   var sd=new RawSecurityDescriptor(x.Acl);
   var acl=sd.DiscretionaryAcl;
   Require(acl!=null&&acl.Count>0&&sd.Owner==null&&sd.Group==null&&sd.SystemAcl==null,"Lista de acceso incompatible.");
   foreach(GenericAce entry in acl){
    var ace=entry as CommonAce;
    Require(ace!=null&&!ace.IsCallback&&ace.AceFlags==AceFlags.None&&
      (ace.AceType==AceType.AccessAllowed||ace.AceType==AceType.AccessDenied),"Permisos especiales. Revisión manual necesaria.");
    string right=ace.AccessMask==0x1f01ff?"control total":ace.AccessMask==0x1301bf?"cambiar":ace.AccessMask==0x1200a9?"lectura":null;
    Require(right!=null,"Permisos personalizados. Revisión manual necesaria.");
    var account=(NTAccount)ace.SecurityIdentifier.Translate(typeof(NTAccount));
    rules.Add(account.Value+" · "+(ace.AceType==AceType.AccessDenied?"denegar ":"permitir ")+right);
   }
   return sd;
  }
  static string Mapping(string letter){
   int length=1024;
   var remote=new StringBuilder(length);
   int result=WNetGetConnection(letter,remote,ref length);
   if(result==2250)return null;
   Check(result);return remote.ToString();
  }
  static void Connect(Resource x,IntPtr parent){
   bool mapped=!String.IsNullOrEmpty(x.Name);
   string existing=mapped?Mapping(x.Name):null;
   if(mapped&&existing==null){
    using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Network\"+x.Name.Substring(0,1))){
     if(key!=null)Require(Same(Convert.ToString(key.GetValue("RemotePath")),x.Path),"La letra está reservada para otra unidad desconectada.");
    }
   }
   if(existing!=null)Require(Same(existing,x.Path),"Letra ocupada por "+existing+". No se ha sustituido.");
   else{
    if(mapped)Require(!Directory.GetLogicalDrives().Any(d=>Same(d.Substring(0,2),x.Name)),"La letra ya está ocupada.");
    var res=new Network{Type=1,Local=mapped?x.Name:null,Remote=x.Path};
    Check(WNetAddConnection3(parent,ref res,null,null,8|(mapped?1:0)));
   }
   if(mapped)Require(Same(Mapping(x.Name),x.Path),"Comprueba la asignación en el Explorador.");
   Require(Directory.Exists(mapped?x.Name+"\\":x.Path),"No se ha podido confirmar el acceso. Revisa la conexión y los permisos.");
  }
  static void CreateShare(Resource x,string folder){
   var sd=Descriptor(x,new List<string>());
   Require(Directory.Exists(folder)&&folder.Length>3&&new DriveInfo(Path.GetPathRoot(folder)).DriveType==DriveType.Fixed,"Elige una carpeta local en un disco fijo.");
   for(var d=new DirectoryInfo(folder);d!=null;d=d.Parent)
    Require((d.Attributes&FileAttributes.ReparsePoint)==0,"No se admiten enlaces ni carpetas redirigidas.");
   var bytes=new byte[sd.BinaryLength];sd.GetBinaryForm(bytes,0);
   var pin=GCHandle.Alloc(bytes,GCHandleType.Pinned);
   try{
    var share=new Share{Name=x.Name,Path=folder,Limit=UInt32.MaxValue,Descriptor=pin.AddrOfPinnedObject()};
    uint error;Check(NetShareAdd(null,502,ref share,out error));
   }finally{pin.Free();}
   string actual;
   Require(ReadAcl(x.Name,out actual)==sd.GetSddlForm(AccessControlSections.Access)&&Same(actual,folder),"Revisa la ruta y los permisos del recurso creado.");
  }
  static bool Installed(string name){
   return Query("SELECT Name FROM Win32_Printer").Any(p=>Same(Convert.ToString(p["Name"]),name));
  }
  static void Print(Resource x){
   if(x.Kind=="Impresora"){
    if(!Installed(x.Path)){
     if(!AddPrinterConnection(x.Path))throw new Win32Exception(Marshal.GetLastWin32Error());
    }
    Require(Installed(x.Path),"Comprueba la cola de impresión en Windows.");
    return;
   }
   Require(!Installed(x.Name),"Ya existe una cola con este nombre. Comprueba el puerto.");
   Require(Query("SELECT Name FROM Win32_PrinterDriver").Any(p=>{
    string driver=Convert.ToString(p["Name"]);
    return Same(driver,x.Driver)||driver.StartsWith(x.Driver+",",StringComparison.OrdinalIgnoreCase);
   }),"Instala primero el controlador "+x.Driver+".");
   string port=null;
   foreach(var p in Query("SELECT * FROM Win32_TCPIPPrinterPort"))
    if(Same(Convert.ToString(p["HostAddress"]),x.Host)&&Convert.ToInt32(p["PortNumber"])==x.Port&&Convert.ToInt32(p["Protocol"])==1){
     port=Convert.ToString(p["Name"]);break;
    }
   var options=new PutOptions{Type=PutType.CreateOnly};
   if(port==null){
    port="WinTrans_"+x.Host+"_"+x.Port;
    using(var cls=new ManagementClass("Win32_TCPIPPrinterPort"))
    using(var p=cls.CreateInstance()){
     p["Name"]=port;p["HostAddress"]=x.Host;p["PortNumber"]=(uint)x.Port;p["Protocol"]=(uint)1;p["SNMPEnabled"]=false;
     p.Put(options);
    }
   }
   using(var cls=new ManagementClass("Win32_Printer"))
   using(var p=cls.CreateInstance()){
    p["DeviceID"]=x.Name;p["DriverName"]=x.Driver;p["PortName"]=port;p["Network"]=false;p["Shared"]=false;
    p.Put(options);
   }
   Require(Query("SELECT Name,PortName FROM Win32_Printer").Any(p=>Same(Convert.ToString(p["Name"]),x.Name)&&Same(Convert.ToString(p["PortName"]),port)),"Revisa la cola y el puerto en Windows.");
  }
  static string Describe(Resource x){
   switch(x.Kind){
    case "Red":
     Require(Letter(x.Name)&&Unc(x.Path),"Ruta o letra de unidad no válida.");
     return x.Path+(String.IsNullOrEmpty(x.Name)?" (esta sesión)":" → "+x.Name+" (persistente)");
    case "Impresora":
     Require(Unc(x.Path)&&x.Path.Substring(2).Split('\\').Length==2,"Impresora WSD o ruta no compatible. Agrégala desde Windows.");
     return "Conectar impresora "+x.Path+". Windows puede solicitar un controlador.";
    case "Impresora IP":
     Require(Server(x.Host)&&x.Port>0&&x.Port<=65535&&Clean(x.Name)&&x.Name.IndexOfAny(Path.GetInvalidFileNameChars())<0&&Clean(x.Driver),"Solo se admiten puertos TCP/IP RAW con controlador instalado.");
     return "Impresora "+x.Name+" en "+x.Host+":"+x.Port+" · "+x.Driver;
    case "Nombre":
     Require(Computer(x.Name),"Nombre de equipo no válido.");
     return "Cambiar el nombre de "+Environment.MachineName+" a "+x.Name+". Desconecta antes el PC antiguo para evitar conflictos. Requiere reinicio.";
    case "Carpeta":
     var rules=new List<string>();Descriptor(x,rules);
     return "Compartir como "+x.Name+" con estos permisos SMB:\r\n"+String.Join("\r\n",rules);
    default:throw new InvalidOperationException("Tipo no compatible.");
   }
  }
  static void Rename(string name){
   foreach(var pc in Query("SELECT * FROM Win32_ComputerSystem")){
    Require(pc["PartOfDomain"]!=null&&!Convert.ToBoolean(pc["PartOfDomain"]),"En dominio, consulta al administrador.");
    using(var input=pc.GetMethodParameters("Rename")){
     input["Name"]=name;
     using(var result=pc.InvokeMethod("Rename",input,null))Check(Convert.ToInt32(result["ReturnValue"]));
    }
    return;
   }
   throw new Exception("No se pudo consultar el equipo.");
  }
  static bool AdminTask(Resource x){return x.Kind=="Nombre"||x.Kind=="Carpeta"||x.Kind=="Impresora IP";}
  static string Run(Resource x,string folder,IntPtr parent){
   Describe(x);
   if(x.Kind=="Nombre"){Rename(x.Name);return "Reinicia y comprueba el nombre "+x.Name;}
   if(x.Kind=="Red")Connect(x,parent);
   else if(x.Kind=="Carpeta")CreateShare(x,folder);
   else {Print(x);return "Cola comprobada. Imprime una página de prueba.";}
   return x.Kind=="Red"?"Acceso comprobado.":"Ruta y permisos SMB comprobados. Revisa los permisos NTFS.";
  }
  public static void Test(){
   Require(Unc(@"\\NAS\Datos de equipo")&&Unc(@"\\192.168.1.5\datos")&&!Unc(@"\\.\C:")&&!Unc(@"\\?\C:\prueba")&&!Unc(@"\\nas\..\datos")&&!Unc("\\\\pc\\datos\n")&&!Unc("C:\\datos"),"Validación de rutas");
   Require(!Letter("AA:")&&Letter("Z:")&&!Computer("PC 1")&&Computer("PC-01")&&!Computer("12"),"Validación de nombres");
   var r=new Report{Conexiones=new List<string>{@"Z: → \\nas\Datos (2025) (unidad guardada)",@"Z: → \\nas\Datos (2025) (OK)"},Compartidas=new List<string>{@"Datos → C:\Datos"},Escritorio=@"C:\Datos\Desktop",Notas=new List<string>()};
   Legacy(r);
   Require(r.Resources.Count==2&&r.Resources[0].Path==@"\\nas\Datos (2025)"&&Desktop(r).Contains("mediante Datos"),"Lectura del informe anterior");
   var folder=r.Resources[1];folder.Acl="D:(A;;0x1200a9;;;WD)";
   Require(Permissions(folder).Contains("lectura"),"Permisos SMB");
   var snapshot=new Report{Version=1,Resources=r.Resources,Red=new List<NetworkInfo>(),Programas=new List<string>(),Notas=new List<string>(),Conexiones=r.Conexiones,Compartidas=r.Compartidas};
   var copy=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Report>(Data.Json(snapshot));
   Require(copy.Resources.Count==2&&Permissions(copy.Resources[1]).Contains("lectura"),"Informe con permisos");
   folder.Acl="D:";bool blocked=false;
   try{Describe(folder);}catch{blocked=true;}
   Require(blocked,"No se admite una lista vacía.");
  }

  public static void Show(Form parent,Report r){
   using(var form=new Form{Text="Restaurar configuración",Width=870,Height=690,MinimumSize=new Size(740,550),StartPosition=FormStartPosition.CenterParent,Font=parent.Font,Icon=parent.Icon,Padding=new Padding(16),BackColor=Color.White}){
    var header=new Label{Dock=DockStyle.Top,Height=82,Text="Origen: "+r.Equipo+"     →     Este PC: "+Environment.MachineName+"\r\n"+
     (Data.Admin()?"Administrador. Para conectar unidades e impresoras compartidas, abre WinTrans como usuario normal.":"Sesión de usuario. Para compartir carpetas, cambiar el nombre o crear impresoras IP, abre como administrador.")+
     "\r\nMarca solo los recursos de confianza. No se copian archivos, contraseñas ni permisos NTFS."};
    var list=new CheckedListBox{Dock=DockStyle.Fill,CheckOnClick=true,HorizontalScrollbar=true,IntegralHeight=false};
    var tasks=new TextBox{Dock=DockStyle.Bottom,Height=186,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical};
    var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=54,Padding=new Padding(0,7,0,0)};
    var review=new Button{Text="Revisar selección…",AutoSize=true,Enabled=false,BackColor=Color.FromArgb(15,79,201),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
    var save=new Button{Text="Guardar tareas…",AutoSize=true};
    var close=new Button{Text="Cerrar",AutoSize=true};
    bar.Controls.AddRange(new Control[]{review,save,close});
    form.Controls.Add(list);form.Controls.Add(tasks);form.Controls.Add(bar);form.Controls.Add(header);
    var items=new List<Resource>(r.Resources);
    if(!Same(r.Equipo,Environment.MachineName)&&!r.EnDominio)items.Add(new Resource{Kind="Nombre",Name=r.Equipo});
    var state=new Dictionary<Resource,string>();
    var software=new List<string>();
    try{
     var current=Data.Programs();
     software.AddRange(r.Programas.Except(current,StringComparer.OrdinalIgnoreCase));
    }catch(Exception e){software.Add("Comprueba los programas manualmente. "+e.Message);}
    var done=new HashSet<Resource>();
    foreach(var item in items)list.Items.Add(item);
    Action refresh=()=>{
     var log=new StringBuilder("TAREAS PENDIENTES · "+Environment.MachineName+"\r\n");
     foreach(var x in items.Where(i=>!done.Contains(i)))log.AppendLine(x+" — "+(state.ContainsKey(x)?state[x]:AdminTask(x)?"Requiere administrador":"Sesión normal"));
     if(items.Count==0)log.AppendLine("Sin recursos restaurables en este informe.");
     log.AppendLine("Revisa el escritorio, los archivos, la sincronización y los programas. Configura IP y grupo desde «Configurar este equipo».");
     log.AppendLine(Desktop(r));
     foreach(var note in r.Notas)log.AppendLine("Aviso de origen: "+note);
     if(done.Count>0)log.AppendLine("\r\nRESULTADOS");
     foreach(var x in done)log.AppendLine(x+" — "+state[x]);
     if(software.Count>0)log.AppendLine("\r\nPROGRAMAS O VERSIONES NO DETECTADOS AQUÍ\r\n"+String.Join("\r\n",software));
     tasks.Text=log.ToString();
    };
    refresh();
    bool busy=false;
    list.ItemCheck+=(s,e)=>{
     var x=(Resource)list.Items[e.Index];
     if(done.Contains(x))e.NewValue=CheckState.Unchecked;
     review.Enabled=list.CheckedItems.Count+(e.NewValue==CheckState.Checked?1:0)-(e.CurrentValue==CheckState.Checked?1:0)>0;
    };
    form.FormClosing+=(s,e)=>{if(busy)e.Cancel=true;};
    close.Click+=(s,e)=>form.Close();
    save.Click+=(s,e)=>{
     using(var dialog=new SaveFileDialog{FileName="Tareas-WinTrans.txt",Filter="Texto (*.txt)|*.txt"})
      if(dialog.ShowDialog(form)==DialogResult.OK)try{File.WriteAllText(dialog.FileName,tasks.Text,Encoding.UTF8);}catch(Exception ex){MessageBox.Show(form,ex.Message);}
    };
    review.Click+=async (s,e)=>{
     var selected=list.CheckedItems.Cast<Resource>().ToList();
     if(selected.Count==0)return;
     busy=true;review.Enabled=list.Enabled=save.Enabled=close.Enabled=false;
     try{
      var handle=form.Handle;
      foreach(var x in selected.OrderBy(a=>a.Kind=="Nombre")){
       try{
        string description=Describe(x),folder=null;
        Require(AdminTask(x)==Data.Admin(),AdminTask(x)?"Vuelve a abrir como administrador.":"Vuelve a abrir como usuario normal.");
        if(x.Kind=="Carpeta"){
         using(var picker=new FolderBrowserDialog{Description="Elige la carpeta local que quieres compartir como "+x.Name+". Origen: "+x.Path}){
          Require(picker.ShowDialog(form)==DialogResult.OK,"Sin carpeta seleccionada.");
          folder=picker.SelectedPath;
         }
         description="Se dará acceso por red a "+folder+" y a su contenido.\r\n"+description;
        }
        Require(MessageBox.Show(form,description+"\r\n\r\n¿Aplicar en "+Environment.MachineName+"?","Confirmar recurso de confianza",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes,"Omitido.");
        header.Text="Comprobando "+x+"… Espera a que Windows responda.";
        state[x]=await System.Threading.Tasks.Task.Run(()=>Run(x,folder,handle));
        done.Add(x);
       }catch(Exception ex){state[x]=ex.Message;}
       list.SetItemChecked(list.Items.IndexOf(x),false);
       refresh();
      }
      header.Text="Completados: "+done.Count+" de "+items.Count+". Revisa y guarda las tareas pendientes.\r\nLos cambios se aplican por separado. Si falla un paso, comprueba los anteriores en Windows.";
      tasks.SelectionStart=0;tasks.ScrollToCaret();
     }finally{busy=false;list.Enabled=save.Enabled=close.Enabled=true;review.Enabled=list.CheckedItems.Count>0;}
    };
    form.ShowDialog(parent);
   }
  }
 }
}
