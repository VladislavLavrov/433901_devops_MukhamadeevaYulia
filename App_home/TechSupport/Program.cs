using Microsoft.Data.SqlClient;
using System.Data;
var builder = WebApplication.CreateBuilder(args);
var cs = builder.Configuration.GetConnectionString("TechSupport") ?? throw new InvalidOperationException("Set ConnectionStrings__TechSupport");
var app = builder.Build();
var master = new SqlConnectionStringBuilder(cs) { InitialCatalog = "master" };
for (var attempt=0;;attempt++) {
    try {
        await using var cn = new SqlConnection(master.ConnectionString); await cn.OpenAsync();
        await using var cmd = new SqlCommand("IF DB_ID(N'TechSupport') IS NULL CREATE DATABASE [TechSupport]", cn); await cmd.ExecuteNonQueryAsync();
        await using var db = new SqlConnection(cs); await db.OpenAsync();
        await using var schema = new SqlCommand(await File.ReadAllTextAsync(Path.Combine(app.Environment.ContentRootPath,"schema.sql")), db); await schema.ExecuteNonQueryAsync();
        break;
    } catch (SqlException) when(attempt<29) { await Task.Delay(2000); }
}
app.UseDefaultFiles(); app.UseStaticFiles();
app.MapGet("/health", async () => { await using var db=new SqlConnection(cs); await db.OpenAsync(); await using var c=new SqlCommand("SELECT DB_NAME()",db); return Results.Ok(new {status="ok",database=await c.ExecuteScalarAsync()}); });
app.MapGet("/api/lookups", async () => new {users=await Lookup("SELECT [Пользователь_Id], [ФИО] FROM dbo.[Пользователи]"), categories=await Lookup("SELECT [Категория_Id],[Название] FROM dbo.[Категории_обращений]"), specialists=await Lookup("SELECT [Специалист_Id],[ФИО] FROM dbo.[Специалисты]"), statuses=await Lookup("SELECT [Статус_Id],[Название] FROM dbo.[Статусы_заявок]")});
app.MapGet("/api/tickets", async () => {
    await using var db=new SqlConnection(cs); await db.OpenAsync();
    await using var c=new SqlCommand(@"SELECT z.[Заявка_Id],z.[Описание_проблемы],z.[Дата_создания],z.[Комментарий],z.[Дата_завершения],p.[ФИО],k.[Название],s.[ФИО],st.[Название],z.[Статус_Id],z.[Специалист_Id] FROM dbo.[Заявки] z LEFT JOIN dbo.[Пользователи] p ON z.[Пользователь_Id]=p.[Пользователь_Id] LEFT JOIN dbo.[Категории_обращений] k ON z.[Категория_Id]=k.[Категория_Id] LEFT JOIN dbo.[Специалисты] s ON z.[Специалист_Id]=s.[Специалист_Id] JOIN dbo.[Статусы_заявок] st ON z.[Статус_Id]=st.[Статус_Id] ORDER BY z.[Заявка_Id] DESC",db);
    await using var r=await c.ExecuteReaderAsync(); var list=new List<object>();
    while(await r.ReadAsync()) list.Add(new {id=r.GetInt32(0),description=V(r,1),created=r.GetDateTime(2),comment=V(r,3),completed=r.IsDBNull(4)?(DateTime?)null:r.GetDateTime(4),user=V(r,5),category=V(r,6),specialist=V(r,7),status=V(r,8),statusId=r.GetInt32(9),specialistId=r.IsDBNull(10)?(int?)null:r.GetInt32(10)});
    return list;
});
app.MapPost("/api/tickets", async (CreateTicket t) => {
    if(string.IsNullOrWhiteSpace(t.Description)||t.Description.Length>1000) return Results.BadRequest("Описание: от 1 до 1000 символов");
    await using var db=new SqlConnection(cs); await db.OpenAsync();
    await using var c=new SqlCommand(@"INSERT dbo.[Заявки]([Описание_проблемы],[Пользователь_Id],[Категория_Id],[Статус_Id]) OUTPUT INSERTED.[Заявка_Id] VALUES(@d,@u,@k,(SELECT TOP 1 [Статус_Id] FROM dbo.[Статусы_заявок] WHERE [Название]=N'Новая'))",db);
    c.Parameters.Add("@d",SqlDbType.NVarChar,1000).Value=t.Description.Trim(); c.Parameters.Add("@u",SqlDbType.Int).Value=t.UserId; c.Parameters.Add("@k",SqlDbType.Int).Value=t.CategoryId;
    try {var id=await c.ExecuteScalarAsync(); return Results.Created($"/api/tickets",new {id});} catch(SqlException e) when(e.Number==547){return Results.BadRequest("Некорректный пользователь или категория");}
});
app.MapPut("/api/tickets/{id:int}", async (int id,UpdateTicket t) => {
    if(t.Comment?.Length>1000) return Results.BadRequest("Комментарий до 1000 символов");
    await using var db=new SqlConnection(cs); await db.OpenAsync();
    await using var c=new SqlCommand(@"UPDATE dbo.[Заявки] SET [Статус_Id]=@s,[Специалист_Id]=@sp,[Комментарий]=@c,[Дата_завершения]=CASE WHEN (SELECT [Название] FROM dbo.[Статусы_заявок] WHERE [Статус_Id]=@s)=N'Выполнена' THEN COALESCE([Дата_завершения],SYSUTCDATETIME()) ELSE NULL END WHERE [Заявка_Id]=@id",db);
    c.Parameters.Add("@s",SqlDbType.Int).Value=t.StatusId;c.Parameters.Add("@sp",SqlDbType.Int).Value=(object?)t.SpecialistId??DBNull.Value;c.Parameters.Add("@c",SqlDbType.NVarChar,1000).Value=(object?)t.Comment??DBNull.Value;c.Parameters.Add("@id",SqlDbType.Int).Value=id;
    try {return await c.ExecuteNonQueryAsync()==0?Results.NotFound():Results.NoContent();} catch(SqlException e) when(e.Number==547){return Results.BadRequest("Некорректный статус или специалист");}
});
app.Run();
async Task<List<object>> Lookup(string sql){await using var db=new SqlConnection(cs);await db.OpenAsync();await using var cmd=new SqlCommand(sql,db);await using var r=await cmd.ExecuteReaderAsync();var l=new List<object>();while(await r.ReadAsync())l.Add(new{id=r.GetInt32(0),name=V(r,1)});return l;}
static string? V(SqlDataReader r,int i)=>r.IsDBNull(i)?null:r.GetString(i);
record CreateTicket(string Description,int UserId,int CategoryId);
record UpdateTicket(int StatusId,int? SpecialistId,string? Comment);
