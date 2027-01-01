using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using System.Diagnostics;
using System.Threading;
[assembly: AssemblyVersion("0.0.2.0")]
[assembly: AssemblyProduct("Windows桌面抽屉")]
[assembly: AssemblyTitle("Windows桌面抽屉 离线安装程序")]
class Setup {
    const string Title="Windows桌面抽屉  0.0.2";
    [STAThread] static int Main(string[] args){
        Application.EnableVisualStyles();
        bool check=args.Length==1 && args[0]=="--verify";
        string temp=Path.Combine(Path.GetTempPath(),"DesktopDrawer-"+Guid.NewGuid().ToString("N"));
        string package=Path.Combine(temp,"Windows-Desktop-Drawer-0.0.2.msi");
        try{
            if(!check && MessageBox.Show("将为当前用户安装 Windows桌面抽屉 0.0.2。\n\n安装位置　%LOCALAPPDATA%\\DesktopDrawer\n包含桌面和开始菜单快捷方式，无需联网。\n\n如正在使用旧版，请先从设置退出程序。\n是否开始安装？",Title,MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK)return 1602;
            Directory.CreateDirectory(temp);
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.msi"))
            using(var dest=new FileStream(package,FileMode.CreateNew,FileAccess.Write))stream.CopyTo(dest);
            if(check){
                using(var sha=System.Security.Cryptography.SHA256.Create())
                using(var file=File.OpenRead(package))
                    return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")==Expected.Hash?0:1;
            }
            var argsMsi="/i \""+package+"\" /passive /norestart";
            var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"msiexec.exe"),argsMsi){UseShellExecute=false};
            int exit;
            using(var p=Process.Start(info)){p.WaitForExit();exit=p.ExitCode;}
            if(exit==1602)return exit;
            if(exit!=0 && exit!=3010)throw new Exception("Windows Installer 返回错误 "+exit+"。请退出旧版后重试。");
            string app=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DesktopDrawer","DesktopDrawer.exe");
            if(!File.Exists(app))throw new Exception("未找到安装后的主程序。");
            if(MessageBox.Show("安装完成。现在打开桌面抽屉吗？",Title,MessageBoxButtons.YesNo,MessageBoxIcon.Information)==DialogResult.Yes)Process.Start(app);
            return exit;
        }catch(Exception e){if(!check)MessageBox.Show(e.Message,Title,MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}
        finally{try{if(File.Exists(package))File.Delete(package);if(Directory.Exists(temp))Directory.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
}

