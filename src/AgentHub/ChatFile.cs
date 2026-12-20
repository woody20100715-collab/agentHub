using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using IOPath=System.IO.Path;

namespace AgentHub
{
    internal partial class Desk
    {
        const string ChatFormat="agenthub.conversations";
        const int ChatFileVersion=1;
        static readonly UTF8Encoding ChatEncoding=new UTF8Encoding(false,true);

        sealed class ChatFile
        {
            public string Format,ExportedUtc;
            public int Version;
            public SavedChat[] Conversations;
        }
        sealed class SavedChat
        {
            public string Title,Updated,ArchivedUtc,Draft,Attachment;
            public string[] MoreAttachments;
            public bool Manual;
            public SavedRole[] Team;
            public SavedTurn[] Turns;
        }
        sealed class SavedRole
        {
            public int Role;
            public string Kind,Name,Model,Effort,Provider;
        }
        sealed class SavedTurn
        {
            public string Prompt,Answer,Fault,Time,Attachment,State;
            public string[] MoreAttachments;
            public bool SameWorkspace;
            public SavedStep[] Steps;
        }
        sealed class SavedStep
        {
            public SavedRole Client;
            public string Action,Assignment,Output,Fault,State,ClientText,Attention;
            public string[] Activity;
            public long Elapsed;
        }
        sealed class ChatImport
        {
            public readonly List<Session> Chats=new List<Session>();
            public readonly List<SavedRole[]> Teams=new List<SavedRole[]>();
            public int Duplicates,Empty,Adjusted,Attachments;
        }
        static string ChatDate(long ticks,DateTimeKind kind)
        {
            return ticks==0?null:new DateTime(ticks,kind).ToString("o",CultureInfo.InvariantCulture);
        }
        static long ChatTicks(string text,bool utc)
        {
            if (utc && String.IsNullOrEmpty(text)) return 0;
            DateTime date;
            if (!DateTime.TryParseExact(text,"o",CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out date) ||
                date.Kind!=(utc?DateTimeKind.Utc:DateTimeKind.Unspecified) || date.Ticks<=0)
                throw new InvalidDataException("聊天日期无效，导入已取消。");
            return date.Ticks;
        }
        static SavedRole SaveRole(Client app,int role,string model,string effort,string provider)
        {
            return new SavedRole { Kind=app.Kind,Name=app.Name,Role=role,Model=model,Effort=effort,Provider=provider };
        }
        static SavedStep SaveStep(Stage stage)
        {
            var state=stage.State==StageState.Working?StageState.Stopped:
                stage.State==StageState.Waiting?StageState.Skipped:stage.State;
            return new SavedStep {
                Client=SaveRole(stage.App,stage.Role,stage.App.Selection,stage.App.Effort,String.IsNullOrEmpty(stage.App.Provider)?null:stage.App.Provider),
                Action=stage.Action,Assignment=stage.Assignment,Output=stage.Output,Fault=stage.Fault,
                State=state.ToString(),Attention=stage.Attention.ToString(),Elapsed=stage.Elapsed,
                Activity=stage.Activity.ToArray(),ClientText=stage.ClientText
            };
        }
        static SavedChat SaveChat(Session chat)
        {
            return new SavedChat {
                Title=chat.Name,Updated=ChatDate(chat.Updated,DateTimeKind.Unspecified),
                ArchivedUtc=ChatDate(chat.ArchivedAtUtc,DateTimeKind.Utc),Draft=chat.Draft,
                Attachment=chat.File==null?null:chat.File.Name,Manual=chat.Manual,
                MoreAttachments=chat.MoreFiles==null?null:chat.MoreFiles.Select(file=>file.Name).ToArray(),
                Team=chat.Team.Select(person=>SaveRole(person.App,person.Role,person.ModelId,person.Strength,person.Provider)).ToArray(),
                Turns=chat.Items.Select(turn=>new SavedTurn {
                    Prompt=turn.Prompt,Answer=turn.Answer,Time=turn.Time,
                    Attachment=turn.File==null?null:turn.File.Name,
                    MoreAttachments=turn.MoreFiles==null?null:turn.MoreFiles.Select(file=>file.Name).ToArray(),
                    SameWorkspace=!turn.SeparateWorkspace && SameFolder(chat.Directory,turn.Directory),
                    State=turn.Running?StageState.Stopped.ToString():turn.State.ToString(),
                    Fault=turn.Running?"导出时本轮仍在运行，导入后未继续执行。":turn.Fault,
                    Steps=turn.Steps.Select(SaveStep).ToArray()
                }).ToArray()
            };
        }
        static string ChatKey(SavedChat chat)
        {
            var content=new {
                chat.Title,chat.Updated,chat.Draft,chat.Attachment,chat.MoreAttachments,
                Messages=chat.Turns.Select(turn=>new {
                    turn.Prompt,turn.Answer,turn.Fault,turn.Time,turn.Attachment,turn.MoreAttachments,turn.State,turn.Steps
                }).ToArray()
            };
            using (var hash=SHA256.Create())
                return Convert.ToBase64String(hash.ComputeHash(ChatEncoding.GetBytes(Serializer().Serialize(content))));
        }
        static string WriteChatFile(string directory,SavedChat[] chats)
        {
            if (chats.Length==0) throw new InvalidDataException("还没有可导出的对话。");
            var data=new ChatFile {
                Format=ChatFormat,Version=ChatFileVersion,ExportedUtc=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture),
                Conversations=chats
            };
            string json=Serializer().Serialize(data);
            Directory.CreateDirectory(directory);
            string stem="agentHub-对话-"+DateTime.Now.ToString("yyyyMMdd-HHmmss",CultureInfo.InvariantCulture);
            string temp=IOPath.Combine(directory,"."+Guid.NewGuid().ToString("N")+".tmp");
            try {
                using (var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using (var writer=new StreamWriter(output,ChatEncoding)) writer.Write(json);
                string file=IOPath.Combine(directory,stem+".json");
                for (int suffix=2;File.Exists(file);suffix++) file=IOPath.Combine(directory,stem+"-"+suffix+".json");
                File.Move(temp,file);
                return file;
            } finally {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
        static ChatFile ReadChatFile(string path)
        {
            var serializer=Serializer();
            string json;
            using (var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                if (stream.Length>3L*serializer.MaxJsonLength+3)
                    throw new InvalidDataException("文件过大，请分批导入对话。");
                using (var input=new StreamReader(stream,ChatEncoding,false)) json=input.ReadToEnd().TrimStart('\uFEFF');
            }
            if (json.Length>serializer.MaxJsonLength) throw new InvalidDataException("文件过大，请分批导入对话。");
            var data=serializer.Deserialize<ChatFile>(json);
            if (data==null || data.Format!=ChatFormat)
                throw new InvalidDataException("请选择由 agentHub 导出的对话 JSON 文件。");
            if (data.Version!=ChatFileVersion) throw new InvalidDataException("不支持该文件版本，请使用相匹配的 agentHub 版本。");
            if (data.Conversations==null || data.Conversations.Length==0)
                throw new InvalidDataException("文件中没有对话记录。");
            return data;
        }
        static string ChatText(string value,int limit=Int32.MaxValue)
        {
            value=value??"";
            if (value.Length>limit || value.IndexOf('\0')>=0) throw new InvalidDataException("对话文本无效或超长。");
            return value;
        }
        static Attachment ImportedFile(string name)
        {
            if (String.IsNullOrEmpty(name)) return null;
            if (String.IsNullOrWhiteSpace(name) || name.Length>255 || name=="." || name==".." ||
                name.IndexOfAny(IOPath.GetInvalidFileNameChars())>=0) throw new InvalidDataException("附件名称无效。");
            return new Attachment { Name=name,Size="仅文件名" };
        }
        static Attachment[] ImportedExtras(string first,string[] names)
        {
            if (names==null || names.Length==0) return null;
            if (String.IsNullOrEmpty(first) || names.Any(String.IsNullOrEmpty))
                throw new InvalidDataException("附件名称无效。");
            return names.Select(ImportedFile).ToArray();
        }
        static StageState ReadState(string text)
        {
            StageState state;
            if (!Enum.TryParse(text,out state) || !Enum.IsDefined(typeof(StageState),state) || state.ToString()!=text)
                throw new InvalidDataException("对话状态无效。");
            if (state==StageState.Working || state==StageState.Waiting) return StageState.Stopped;
            return state;
        }
        static void CheckRole(SavedRole saved)
        {
            if (saved==null || saved.Role<0 || saved.Role>2 || String.IsNullOrWhiteSpace(saved.Kind) ||
                String.IsNullOrWhiteSpace(saved.Name)) throw new InvalidDataException("对话分工信息不完整。");
            ChatText(saved.Name,200);
            ChatText(saved.Kind,80);
            ChatText(saved.Model,256);
            ChatText(saved.Effort,64);
            ChatText(saved.Provider,160);
        }
        static Stage ReadStep(SavedStep saved)
        {
            if (saved==null || saved.Activity==null || saved.Elapsed<0 || saved.Elapsed>TimeSpan.MaxValue.TotalMilliseconds)
                throw new InvalidDataException("协作记录无效。");
            var role=saved.Client;
            CheckRole(role);
            var stage=new Stage {
                Action=ChatText(saved.Action,64),Assignment=ChatText(saved.Assignment),Role=role.Role,
                App=new Client(role.Kind,role.Kind,role.Name) { Selection=role.Model??"",Effort=role.Effort??"",Provider=role.Provider??"" },
                State=ReadState(saved.State),Elapsed=saved.Elapsed,Output=ChatText(saved.Output),
                Fault=ChatText(saved.Fault),ClientText=ChatText(saved.ClientText),
                Activity=saved.Activity.Select(message=>ChatText(message)).ToList()
            };
            AlertKind attention;
            if (!String.IsNullOrEmpty(saved.Attention) && Enum.TryParse(saved.Attention,out attention) &&
                Enum.IsDefined(typeof(AlertKind),attention)) stage.Attention=attention;
            return stage;
        }
        static Session ReadChat(SavedChat saved)
        {
            if (saved==null || saved.Turns==null || saved.Team==null || String.IsNullOrWhiteSpace(saved.Title))
                throw new InvalidDataException("对话记录不完整，未导入任何内容。");
            foreach (var role in saved.Team) CheckRole(role);
            var chat=new Session {
                Name=ChatText(saved.Title,256),Draft=ChatText(saved.Draft,20000),Manual=saved.Manual,
                File=ImportedFile(saved.Attachment),Updated=ChatTicks(saved.Updated,false),
                MoreFiles=ImportedExtras(saved.Attachment,saved.MoreAttachments),
                ArchivedAtUtc=ChatTicks(saved.ArchivedUtc,true)
            };
            foreach (var turn in saved.Turns) {
                if (turn==null || turn.Steps==null) throw new InvalidDataException("对话中的消息不完整。");
                chat.Items.Add(new Turn {
                    Prompt=ChatText(turn.Prompt,20000),Answer=ChatText(turn.Answer),Fault=ChatText(turn.Fault),
                    File=ImportedFile(turn.Attachment),Time=ChatText(turn.Time,64),State=ReadState(turn.State),
                    MoreFiles=ImportedExtras(turn.Attachment,turn.MoreAttachments),
                    Expanded=false,Steps=turn.Steps.Select(ReadStep).ToList(),
                    PendingContext=turn.SameWorkspace,SeparateWorkspace=!turn.SameWorkspace
                });
            }
            return chat;
        }
        static ChatImport PrepareImport(string path,SavedChat[] existing)
        {
            var data=ReadChatFile(path);
            var result=new ChatImport();
            var known=new HashSet<string>(existing.Select(ChatKey),StringComparer.Ordinal);
            foreach (var saved in data.Conversations) {
                var chat=ReadChat(saved);
                if (!HasArchiveContent(chat)) { result.Empty++;continue; }
                if (!known.Add(ChatKey(saved))) { result.Duplicates++;continue; }
                result.Attachments+=chat.Items.Sum(turn=>turn.Files.Count())+chat.Files.Count();
                result.Chats.Add(chat);
                result.Teams.Add(saved.Team);
            }
            return result;
        }
        void BindImportedChats(ChatImport result)
        {
            for (int index=0;index<result.Chats.Count;index++) {
                var chat=result.Chats[index];
                var members=new List<Member>();
                bool adjusted=false;
                foreach (var role in result.Teams[index]) {
                    var local=clients.FirstOrDefault(client=>client.Kind==role.Kind && client.Name==role.Name);
                    if (local==null) {
                        adjusted=true;
                        local=clients.FirstOrDefault(client=>client.Kind==role.Kind && IsBuiltin(client));
                    }
                    if (local==null || members.Any(member=>member.App==local)) { adjusted=true;continue; }
                    var person=new Member(role.Role,local);
                    if (role.Model!=null) {
                        if ((role.Model=="" || ValidModel(role.Model)) &&
                            (String.IsNullOrEmpty(role.Effort) || ValidLevel(role.Effort)) &&
                            (String.IsNullOrEmpty(role.Provider) || ValidModel(role.Provider))) {
                            person.ModelId=role.Model;
                            person.Strength=role.Effort;
                            person.Provider=role.Provider;
                        } else adjusted=true;
                    }
                    members.Add(person);
                }
                chat.Team=members.OrderBy(member=>member.Role).ToArray();
                if (!ValidTeam(chat.Team)) { chat.Team=Defaults();chat.Manual=false;adjusted=true; }
                if (adjusted) result.Adjusted++;
                chat.Directory=DefaultFolder;
                chat.AutomaticFolder=preferredFolder=="";
                foreach (var turn in chat.Items) {
                    turn.Directory=chat.Directory;
                    turn.AutomaticFolder=chat.AutomaticFolder;
                }
            }
        }
    }
}
