using SQLite;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Networking;


[Table("Users")]
public class User
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string Account { get; set; }
    public string Password { get; set; }
    public string Salt { get; set; }
}

[Table("Workpieces")]
public class Workpiece
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string Name { get; set; }
    public int HolesCounts { get; set; }
    public string ImagePath { get; set; }
    public string Editor { get; set; }
    public DateTime CreatedTime { get; set; }
    public DateTime UpdatedTime { get; set; }
    public string HolesInfo { get; set; }
    public string Note { get; set; }
}

[Table("Wrenches")]
public class Wrench
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string MacAddress { get; set; }
    public string Name { get; set; }
    public string ConnectID { get; set; }
    public string ServiceUUID { get; set; }
    public string CharacteristicUUID { get; set; }
    public byte WrenchID { get; set; }
    public float MaxTorque { get; set; }
    public float MinTorque { get; set; }
    public bool Angle { get; set; }
    public bool QC { get; set; }
    public bool QCt { get; set; }
    public bool PAL { get; set; }
    public bool TorqueCurve { get; set; }
    public string SupportedUnits { get; set; }
}

[Table("Tasks")]
public class Task
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string Name { get; set; }
    public string Code { get; set; }
    public string Note { get; set; }
    public string Editor { get; set; }
    public DateTime CreatedTime { get; set; }
    public DateTime UpdatedTime { get; set; }
    public string WrenchName { get; set; }
    public int Screws { get; set; }
    public float Torque { get; set; }
    public float Angle { get; set; }
    public string Units { get; set; }
    public string LockMode { get; set; }
    public bool CW { get; set; }
    public bool NGGO { get; set; }
}

[Table("Jobs")]
public class Job
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    [Indexed]
    public string Name { get; set; }
    public string Code { get; set; }
    public string Note { get; set; }
    public string Editor { get; set; }
    public DateTime CreatedTime { get; set; }
    public DateTime UpdatedTime { get; set; }
    public string TaskList { get; set; }
}

[Table("Settings")]
public class Setting
{
    [PrimaryKey]
    public int Id { get; set; } = 1; // 設定一個固定的主鍵，確保只有一筆主機資料
    public string HostIP { get; set; }
    public int HostPort { get; set; }
    public float Confidence { get; set; }
    public int SelectedWorkpieceID { get; set; }
    public int HistoryPageSize { get; set; }
}

[Table("Data")]
public class Data
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    public string Wrench { get; set; }
    public float Torque { get; set; }
    public float Angle { get; set; }
    public float Target { get; set; }
    public string Mode { get; set; }
    public string Unit { get; set; }
    public bool isCW { get; set; }
    public string Result { get; set; }
    public int ScrewIndex { get; set; }
    public float UpperLimit { get; set; }
    public float LowerLimit { get; set; }
    public string JobName { get; set; }
    public string TaskName { get; set; }
    [Indexed]
    public DateTime Time { get; set; }
    public string Operator { get; set; }
}


public static class PasswordHasher
{
    public static void HashPassword(string password, out string hash, out string salt)
    {
        // generate 16 byte random salt
        byte[] saltBytes = new byte[16];
        using (var rng = RandomNumberGenerator.Create())
            rng.GetBytes(saltBytes);
        salt = Convert.ToBase64String(saltBytes);

        // use PBKDF2 + SHA256 hash
        using (var pbkdf2 = new Rfc2898DeriveBytes(password, saltBytes, 100_000, HashAlgorithmName.SHA256))
        {
            byte[] hashBytes = pbkdf2.GetBytes(32); // 32 bytes = 256 bit
            hash = Convert.ToBase64String(hashBytes);
        }
    }

    public static bool VerifyPassword(string password, string storedHash, string storedSalt)
    {
        byte[] saltBytes = Convert.FromBase64String(storedSalt);
        using (var pbkdf2 = new Rfc2898DeriveBytes(password, saltBytes, 100_000, HashAlgorithmName.SHA256))
        {
            byte[] hashBytes = pbkdf2.GetBytes(32);
            string hash = Convert.ToBase64String(hashBytes);
            return hash == storedHash;
        }
    }
}

public class DatabaseManager : MonoBehaviour
{
    public static DatabaseManager Instance { get; private set; }

    [SerializeField]
    private bool UseDefaultDatabase = true;

    private SQLiteConnection db;
    private const string DatabaseFileName = "EclatorqDB.db";
    private string DBPath;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    private void Start()
    {
        DBPath = Path.Combine(Application.persistentDataPath, DatabaseFileName);
        StartCoroutine(SetupDatabase());
    }

    private IEnumerator SetupDatabase()
    {
        if (!File.Exists(DBPath))
        {
            Debug.Log($"Database file not found at {DBPath}. Starting copy from StreamingAssets.");
            yield return CopyDB();
        }
        else
        {
            Debug.Log($"Database file found at {DBPath}.");
            if (UseDefaultDatabase)
            {
                yield return CopyDB();
            }
        }

        db = new SQLiteConnection(DBPath);
        db.CreateTable<User>();
        db.CreateTable<Workpiece>();
        db.CreateTable<Wrench>();
        db.CreateTable<Job>();
        db.CreateTable<Task>();
        db.CreateTable<Setting>();
        db.CreateTable<Data>();
    }

    private IEnumerator CopyDB()
    {
        string sourcePath = Path.Combine(Application.streamingAssetsPath, DatabaseFileName);
        //Android WebGL use UnityWebRequest
        if (sourcePath.Contains("://") || sourcePath.Contains(":///"))
        {
            using (UnityWebRequest www = UnityWebRequest.Get(sourcePath))
            {
                yield return www.SendWebRequest();
                if (www.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogError($"Failed to load DB from StreamingAssets: {www.error}");
                }
                else
                {
                    File.WriteAllBytes(DBPath, www.downloadHandler.data);
                    Debug.Log("Successfully copied DB file from StreamingAssets.");
                }
            }
        }
        // deal with PC/Mac/Editor use File.Copy
        else
        {
            try
            {
                File.Copy(sourcePath, DBPath, true);
                Debug.Log($"Successfully copied DB file from {sourcePath} to {DBPath}.");
            }
            catch (FileNotFoundException)
            {
                Debug.LogWarning($"Source DB file NOT found in StreamingAssets at {sourcePath}.");
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"An error occurred during File.Copy: {ex.Message}");
            }
        }
        yield break;
    }

    public bool AddUser(string account, string password)
    {
        if (ExistedUser(account))
        {
            return false;
        }
        PasswordHasher.HashPassword(password, out string hash, out string salt);
        var newUser = new User
        {
            Account = account,
            Password = hash,
            Salt = salt
        };
        db.Insert(newUser);
        return true;
    }

    public bool ExistedUser(string account)
    {
        return db.Table<User>().Any(a => a.Account == account);
    }

    public bool VerifyUserCredentials(string account, string password)
    {
        var user = db.Table<User>().FirstOrDefault(a => a.Account == account);
        if (user == null)
        {
            return false;
        }
        bool isValid = PasswordHasher.VerifyPassword(password, user.Password, user.Salt);
        return isValid;
    }

    public bool RemoveUser(string account)
    {
        if (!ExistedUser(account))
        {
            return false;
        }
        var user = db.Table<User>().FirstOrDefault(a => a.Account == account);
        db.Delete(user);
        return true;
    }

    public bool UpdateUser(string oldAccount, string newAccount, string password)
    {
        if (!ExistedUser(oldAccount))
        {
            return false;
        }
        var user = db.Table<User>().FirstOrDefault(a => a.Account == oldAccount);
        user.Account = newAccount;
        PasswordHasher.HashPassword(password, out string hash, out string salt);
        user.Password = hash;
        user.Salt = salt;
        db.Update(user);
        return true;
    }

    public bool AddWorkpiece(string name, int holes, string imagePath, string info, string note)
    {
        if (ExistedWorkpiece(name))
        {
            return false;
        }
        var newWorkpiece = new Workpiece
        {
            Name = name,
            HolesCounts = holes,
            ImagePath = imagePath,
            Editor = GlobalVar.userName,
            CreatedTime = DateTime.Now,
            UpdatedTime = DateTime.Now,
            HolesInfo = info,
            Note = note
        };
        db.Insert(newWorkpiece);
        return true;
    }

    public bool ExistedWorkpiece(string name)
    {
        return db.Table<Workpiece>().Any(w => w.Name == name);
    }

    public Workpiece FindWorkpiece(string name)
    {
        return db.Table<Workpiece>().FirstOrDefault(w => w.Name == name);
    }

    public Workpiece FindWorkpieceWithID(int id)
    {
        return db.Table<Workpiece>().FirstOrDefault(w => w.Id == id);
    }

    //@TODO 當配方刪除時，檢查配方ID是否為當前已選擇的配方ID，若是則變為-1
    public bool RemoveWorkpiece(string name)
    {
        if (!ExistedWorkpiece(name))
        {
            return false;
        }
        var workpiece = db.Table<Workpiece>().FirstOrDefault(w => w.Name == name);
        db.Delete(workpiece);
        return true;
    }

    public bool UpdateWorkpiece(string oldWorkpieceName, string newWorkpieceName, int holes, string imagePath, string info, string note)
    {
        if (!ExistedWorkpiece(oldWorkpieceName))
        {
            return false;
        }
        var workpiece = db.Table<Workpiece>().FirstOrDefault(w => w.Name == oldWorkpieceName);
        workpiece.Name = newWorkpieceName;
        workpiece.HolesCounts = holes;
        workpiece.ImagePath = imagePath;
        workpiece.Editor = GlobalVar.userName;
        workpiece.UpdatedTime = DateTime.Now;
        workpiece.HolesInfo = info;
        workpiece.Note = note;
        db.Update(workpiece);
        return true;
    }

    public List<Workpiece> GetAllWorkpieces()
    {
        return db.Table<Workpiece>().ToList();
    }

    public bool AddWrench(string macAddress, string name, string connectID, string serviceID, string characteristicID, byte wrenchId, float maxTorque, float minTorque, bool angle, bool qc, bool qct, bool pal, bool torqueCurve, List<string> supportedUnits)
    {
        if (ExistedWrench(macAddress))
        {
            return false;
        }
        var wrench = new Wrench
        {
            MacAddress = macAddress,
            Name = name,
            ConnectID = connectID,
            ServiceUUID = string.IsNullOrEmpty(serviceID) ? null : serviceID,
            CharacteristicUUID = string.IsNullOrEmpty(characteristicID) ? null : characteristicID,
            WrenchID = wrenchId,
            MaxTorque = maxTorque,
            MinTorque = minTorque,
            Angle = angle,
            QC = qc,
            QCt = qct,
            PAL = pal,
            TorqueCurve = torqueCurve,
            SupportedUnits = (supportedUnits == null || supportedUnits.Count == 0)
                            ? null
                            : string.Join(",", supportedUnits),
        };
        db.Insert(wrench);
        return true;
    }

    public bool ExistedWrench(string macAddress)
    {
        return db.Table<Wrench>().Any(w => w.MacAddress == macAddress);
    }

    public Wrench FindWrench(string name)
    {
        Wrench wrench = db.Table<Wrench>().FirstOrDefault(w => w.MacAddress == name);
        if (wrench == null)
        {
            wrench = db.Table<Wrench>().FirstOrDefault(w => w.Name == name);
        }
        return wrench;
    }

    public bool RemoveWrench(string macAddress)
    {
        if (!ExistedWrench(macAddress))
        {
            return false;
        }
        Wrench wrench = db.Table<Wrench>().FirstOrDefault(w => w.MacAddress == macAddress);
        db.Delete(wrench);
        return true;
    }

    public bool UpdateWrench(string macAddress, string oldWrenchName, string newWrenchName, string connectID, string serviceID, string characteristicID, byte wrenchId, float maxTorque, float minTorque, bool angle, bool qc, bool qct, bool pal, bool torqueCurve, List<string> supportedUnits)
    {
        if (!ExistedWorkpiece(macAddress))
        {
            return false;
        }
        var wrench = db.Table<Wrench>().FirstOrDefault(w => w.MacAddress == macAddress);
        //MacAddress is unchangeable
        wrench.Name = newWrenchName;
        wrench.ConnectID = connectID;
        wrench.ServiceUUID = string.IsNullOrEmpty(serviceID) ? null : serviceID;
        wrench.CharacteristicUUID = string.IsNullOrEmpty(characteristicID) ? null : characteristicID;
        wrench.WrenchID = wrenchId;
        wrench.MaxTorque = maxTorque;
        wrench.MinTorque = minTorque;
        wrench.Angle = angle;
        wrench.QC = qc;
        wrench.QCt = qct;
        wrench.PAL = pal;
        wrench.TorqueCurve = torqueCurve;
        wrench.SupportedUnits = (supportedUnits == null || supportedUnits.Count == 0)
                            ? null
                            : string.Join(",", supportedUnits);
        db.Update(wrench);
        return true;
    }

    public List<Wrench> GetAllWrenches()
    {
        return db.Table<Wrench>().ToList();
    }

    public bool AddTask(string name, string code, string note, string wrenchName, int screws, float torque, float angle, string unit, string mode, bool cw, bool nggo)
    {
        if (ExistedTask(name))
        {
            return false;
        }
        var task = new Task
        {
            Name = name,
            Code = code,
            Editor = GlobalVar.userName,
            CreatedTime = DateTime.Now,
            UpdatedTime = DateTime.Now,
            WrenchName = wrenchName,
            Screws = screws,
            Torque = torque,
            Angle = angle,
            Units = unit,
            LockMode = mode,
            CW = cw,
            NGGO = nggo,
            Note = note
        };
        int rowsAffected = db.Insert(task);
        return true;
    }

    public bool ExistedTask(string name)
    {
        bool byName = db.Table<Task>().Any(t => t.Name == name);
        if (byName) return true;

        bool byCode = db.Table<Task>().Any(t => t.Code == name);
        return byCode;
    }

    public Task FindTask(string name)
    {
        return db.Table<Task>().FirstOrDefault(t => t.Name == name);
    }

    public Task FindTaskByID(int id)
    {
        return db.Table<Task>().FirstOrDefault(t => t.Id == id);
    }

    public bool RemoveTask(string name)
    {
        if (!ExistedTask(name))
        {
            return false;
        }
        var task = db.Table<Task>().FirstOrDefault(t => t.Name == name);
        db.Delete(task);
        return true;
    }

    public bool UpdateTask(string oldTaskName, string newTaskName, string wrenchName, int screws, float torque, int angle, string unit, string note)
    {
        if (!ExistedTask(oldTaskName))
        {
            return false;
        }
        var task = db.Table<Task>().FirstOrDefault(t => t.Name == oldTaskName);
        task.Name = newTaskName;
        task.Editor = GlobalVar.userName;
        task.UpdatedTime = DateTime.Now;
        task.WrenchName = wrenchName;
        task.Screws = screws;
        task.Torque = torque;
        task.Angle = angle;
        task.Units = unit;
        task.Note = note;
        db.Update(task);
        return true;
    }

    public List<Task> GetAllTasks()
    {
        return db.Table<Task>().ToList();
    }

    public bool AddJob(string name, string code, string note, string list)
    {
        if (ExistedJob(name))
        {
            return false;
        }
        var job = new Job
        {
            Name = name,
            Code = code,
            Editor = GlobalVar.userName,
            CreatedTime = DateTime.Now,
            UpdatedTime = DateTime.Now,
            TaskList = list,
            Note = note
        };
        db.Insert(job);
        return true;
    }

    public bool ExistedJob(string name)
    {
        bool byName = db.Table<Job>().Any(j => j.Name == name);
        if (byName) return true;

        bool byCode = db.Table<Job>().Any(j => j.Code == name);
        return byCode;
    }

    public Job FindJob(string name)
    {
        return db.Table<Job>().FirstOrDefault(j => j.Name == name);
    }

    public bool RemoveJob(string name)
    {
        if (!ExistedJob(name))
        {
            return false;
        }
        var job = db.Table<Job>().FirstOrDefault(j => j.Name == name);
        db.Delete(job);
        return true;
    }

    public bool UpdateJob(string oldJobName, string newJobName, string list, string note)
    {
        if (!ExistedJob(oldJobName))
        {
            return false;
        }
        var job = db.Table<Job>().FirstOrDefault(j => j.Name == oldJobName);
        job.Name = newJobName;
        job.Editor = GlobalVar.userName;
        job.UpdatedTime = DateTime.Now;
        job.TaskList = list;
        job.Note = note;
        db.Update(job);
        return true;
    }

    public List<Job> GetAllJobs()
    {
        return db.Table<Job>().ToList();
    }

    #region settings Table functions
    public Setting setDefaultSettingValues()
    {
        Debug.LogWarning("資料庫中沒有設定資料，將使用預設值。");
        Setting setting = new Setting
        {
            HostIP = GlobalVar.host_Ip,
            HostPort = GlobalVar.host_Port,
            Confidence = GlobalVar.scoreThreshold,
            SelectedWorkpieceID = -1,
            HistoryPageSize = GlobalVar.history_Page_Size
        };
        db.Insert(setting);
        Debug.Log($"使用預設設定: HostIP={GlobalVar.host_Ip}, HostPort={GlobalVar.host_Port}, Confidence={GlobalVar.scoreThreshold}, SelectedWorkpieceID={GlobalVar.scoreThreshold}, HistoryPageSize={GlobalVar.history_Page_Size}");
        return setting;
    }

    public Setting GetSetting()
    {
        Debug.Log($"從資料庫載入設定...");
        Setting setting = db.Table<Setting>().FirstOrDefault();
        if (setting == null)
        {
            // 如果沒有設定資料，則新增一筆
            setting = setDefaultSettingValues();
        }
        else
        {
            Debug.Log($"載入設定完成: HostIP={setting.HostIP}, HostPort={setting.HostPort}, Confidence={setting.Confidence}, SelectedWorkpieceID={setting.SelectedWorkpieceID}, HistoryPageSize={setting.HistoryPageSize}");
        }
        SaveSetting(setting);
        return setting;
    }

    public void SaveSetting(Setting setting)
    {
        GlobalVar.host_Ip = setting.HostIP;
        GlobalVar.host_Port = setting.HostPort;
        GlobalVar.scoreThreshold = setting.Confidence;
        GlobalVar.history_Page_Size = setting.HistoryPageSize;
        Debug.Log("Save setting table success.");
    }

    public void UpdateSetting(string hostIP, int hostPort, float confidence, int pageSize)
    {
        Setting setting = db.Table<Setting>().FirstOrDefault();
        setting.HostIP = hostIP;
        setting.HostPort = hostPort;
        setting.Confidence = confidence;
        setting.HistoryPageSize = pageSize;
        db.Update(setting);
        SaveSetting(setting);
        Debug.Log("Update setting table success.");
    }

    #endregion
    #region 
    public void SaveSelectedWorkpiece(int workpieceID)
    {
        Setting setting = GetSetting();
        setting.SelectedWorkpieceID = workpieceID;
        db.Update(setting);
        Debug.Log("Write selected workpiece ID to setting table success.");
    }

    public int GetSelectedWorkpieceID()
    {
        Setting setting = GetSetting();
        return setting.SelectedWorkpieceID;
    }

    #endregion

    public void AddData(string name, float torque, float angle, float target, string mode, string unit, bool is_CW, string result, int screwIndex, float upperLimit, float lowerLimit, string jobName, string taskName)
    {
        var data = new Data
        {
            Wrench = name,
            Torque = torque,
            Angle = angle,
            Target = target,
            Mode = mode,
            Unit = unit,
            isCW = is_CW,
            Result = result,
            ScrewIndex = screwIndex,
            UpperLimit = upperLimit,
            LowerLimit = lowerLimit,
            JobName = jobName,
            TaskName = taskName,
            Time = DateTime.Now,
            Operator = GlobalVar.userName,
        };
        db.Insert(data);
    }

    public List<Dictionary<string, string>> FindFilteredData(string wrenchName = null, string mode = null, string result = null, bool? isCW = null)
    {
        IQueryable<Data> query = db.Table<Data>().AsQueryable();

        if (!string.IsNullOrEmpty(wrenchName))
        {
            query = query.Where(d => d.Wrench == wrenchName);
        }
            
        if (!string.IsNullOrEmpty(mode))
        {
            query = query.Where(d => d.Mode == mode);
        }

        var resultMap = new Dictionary<string, List<string>>()
        {
            { "Pass", new List<string>{ "Pass", "Pass-NoLimit" } },
            { "NG", new List<string>{ "NG-BelowLimit", "NG-ExceedLimit", "NG-AngleBelowLimit_PAL" } }
        };

        if (!string.IsNullOrEmpty(result))
        {
            if (resultMap.ContainsKey(result))
            {
                var validResults = resultMap[result];
                query = query.Where(d => validResults.Contains(d.Result));
            }
            else
            {
                query = query.Where(d => d.Result == result);
            }
        }
            
        if (isCW.HasValue)
        {
            query = query.Where(d => d.isCW == isCW.Value);
        }
            
        List<Data> filteredList = query.ToList();
        List<Dictionary<string, string>> dictList = new List<Dictionary<string, string>>();
        foreach (Data data in filteredList)
        {
            dictList.Add(new Dictionary<string, string>
            {
                { "Id", data.Id.ToString() },
                { "Wrench", data.Wrench },
                { "Torque", data.Torque.ToString("F2") },
                { "Angle", data.Angle.ToString("F2") },
                { "Target", data.Target.ToString("F2") },
                { "Mode", data.Mode },
                { "Unit", data.Unit },
                { "isCW", data.isCW ? "CW" : "CCW" },
                { "Result", data.Result },
                { "ScrewIndex", data.ScrewIndex.ToString() },
                { "UpperLimit", data.UpperLimit.ToString("F2") },
                { "LowerLimit", data.LowerLimit.ToString("F2") },
                { "JobName", data.JobName },
                { "TaskName", data.TaskName },
                { "Time", data.Time.ToString("yyyy-MM-dd HH:mm:ss") },
                { "Operator", data.Operator }
            });
        }
        return dictList;
    }

    public List<string> GetHeaderNames()
    {
        Type dataType = typeof(Data);
        PropertyInfo[] properties = dataType.GetProperties(BindingFlags.Public | BindingFlags.Instance);
        List<string> headerNames = new List<string>();
        foreach (PropertyInfo property in properties)
        {
            headerNames.Add(property.Name);
        }
        return headerNames;
    }

    public void RemoveAllData()
    {
        db.DeleteAll<Data>();
    }

    private void OnApplicationQuit()
    {
        Debug.Log("Exit program close Database connection");
        if (db != null)
        {
            db.Close();
        }
    }
}