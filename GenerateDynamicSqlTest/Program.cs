using GenerateDynamicSql.Generation;
using GenerateDynamicSql.Models;
using GenerateDynamicSql.Parsing;
using System.Drawing;

string query = "\r\n\r\ncreate PROCEDURE [emp].[spGet]\r\n\t@AActionState TINYINT,\r\n\t@AOrganID UNIQUEIDENTIFIER,\r\n\t@ATrackingCode NVARCHAR(100),\r\n\t@AUserPositionID UNIQUEIDENTIFIER,\r\n\t@AUserOrganID UNIQUEIDENTIFIER,\r\n\t@ANationalCode VARCHAR(10),\t\t\t\r\n\t@AFirstName NVARCHAR(100),\t\t\t\r\n\t@ALastName NVARCHAR(100),\t\r\n\t@AGetTotalCount BIT,\r\n\t@APageSize INT,\r\n\t@APageIndex INT,\r\n\t@ASortExp VARCHAR(MAX)\r\n--WITH ENCRYPTION\r\nAS\r\nBEGIN\r\n\tSET NOCOUNT ON;\r\n\tSET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;\r\n\tDECLARE \r\n\t\t@ActionState TINYINT = @AActionState,\r\n\t\t@OrganID UNIQUEIDENTIFIER = @AOrganID,\r\n\t\t@TrackingCode NVARCHAR(100) = @ATrackingCode,\r\n\t\t@UserPositionID UNIQUEIDENTIFIER = @AUserPositionID,\r\n\t\t@UserOrganID UNIQUEIDENTIFIER = @AUserOrganID,\r\n\t\t@NationalCode VARCHAR(12) = LTRIM(RTRIM(@ANationalCode)),\r\n\t\t@FirstName NVARCHAR(50) = LTRIM(RTRIM(@AFirstName)),\r\n\t\t@LastName NVARCHAR(50) = LTRIM(RTRIM(@ALastName)),\r\n\t\t@GetTotalCount BIT = COALESCE(@AGetTotalCount, 0),\r\n\t\t@PageSize INT = COALESCE(@APageSize,20),\r\n\t\t@PageIndex INT = COALESCE(@APageIndex, 1),\r\n\t\t@SortExp VARCHAR(MAX) = LTRIM(RTRIM(@ASortExp)),\r\n\t\t@UserOrganNode HIERARCHYID\r\n\r\n\tSET @UserOrganNode = (SELECT TOP 1 HigherPositionNode FROM pbl.Department WHERE ID = @UserOrganID)\r\n\r\n\tIF @PageIndex = 0 \r\n\tBEGIN\r\n\t\tSET @pagesize = 10000000\r\n\t\tSET @PageIndex = 1\r\n\tEND\r\n\r\n\t;WITH Flow AS \r\n\t(\r\n\t\tSELECT  DocumentID  \r\n\t\tFROM pbl.DocumentFlow flow\r\n\t\t\tINNER JOIN pbl.BaseDocument doc ON doc.ID = flow.DocumentID\r\n\t\t\tLEFT JOIN [Kama.Aro.Organization].org.Position ToPosition ON ToPosition.ID = flow.ToPositionID\r\n\t\tWHERE\r\n\t\t\tToPositionID = @UserPositionID\r\n        GROUP BY DocumentID \r\n\t )\r\n\t, FirstFlow AS\r\n\t(\t\r\n\t\tSELECT [Date], DocumentID, FromPositionID, department.ID ApplicantOrganID, department.[Name] ApplicantOrganName\r\n\t \r\n\t\tFROM pbl.DocumentFlow flow\r\n\t\tINNER JOIN org.Position position ON position.ID = flow.FromPositionID\r\n\t\tINNER JOIN org.Department department ON department.ID = position.DepartmentID\r\n\t\tWHERE flow.FromDocState = 1\r\n\t\t\tAND flow.ToDocState = 1\r\n\t)\r\n\t, MainSelect AS \r\n\t(\r\n\t\tSELECT \r\n\t\t\trequest.[ID],\r\n\t\t\trequest.[SourceOrganID],\r\n\t\t\tSourceOrgan.[Name] SourceOrganName,\r\n\t\t\trequest.[OldMissionRequestID],\r\n\t\t\trequest.[EmployeeInfoID], \r\n\t\t\trequest.[DestinationOrganID],\r\n\t\t\tDestinationOrgan.[Name] DestinationOrganName,\r\n\r\n\t\t\trequest.[StartDate],\r\n\t\t\trequest.[EndDate],\r\n\t\t\trequest.[MissionType],\r\n\t\t\trequest.[PaymentType],\r\n\t\t\trequest.IndividualID,\r\n\r\n\t\t\trequest.Type,\r\n\t\t\trequest.AgentType,\r\n\t\t\trequest.UncommonTypeMissionRequestID,\r\n\t\t\tUncommonTypeMissionRequest.[Name] UncommonTypeMissionRequestName,\r\n\r\n\t\t\tindi.NationalCode,\r\n\t\t\tindi.FirstName,\r\n\t\t\tindi.LastName,\r\n\t\t\tinfo.EmploymentType,\r\n\t\t\tinfo.EducationDegree,\r\n\t\t\tinfo.[EducationFieldID],\r\n\t\t\ted.[Name] EducationFieldName,\r\n\t\t\tinfo.Number EmployeeInfoNumber,\r\n\t\t\tFirstFlow.ApplicantOrganID,\r\n\t\t\tFirstFlow.ApplicantOrganName,\r\n\t\t\tBaseDocument.[Type] DocumentType,\r\n\t\t\tBaseDocument.TrackingCode,\r\n\t\t\tBaseDocument.Number,\r\n\t\t\tFirstFlow.[Date] CreationDate,\r\n\t\t\tlastFlow.ID LastFlowID,\r\n\t\t\tlastFlow.SendType LastSendType,\r\n\t\t\tCAST(COALESCE(lastFlow.ToDocState, 0) AS TINYINT) LastDocState,\r\n\t\t\tLastFlow.[Date] LastFlowDate,\r\n\t\t\tLastFlow.ReadDate LastReadDate,\r\n\t\t\tLastFlow.FromUserID LastFromUserID,\r\n\t\t\tFirstFlow.ApplicantOrganID OrganID,\r\n\t\t\tOrgan.[Name] OrganName\r\n\t\tFROM [emp].[MissionRequest] request\r\n\t\t\tINNER JOIN pbl.BaseDocument BaseDocument on BaseDocument.ID = request.ID\r\n\t\t\tINNER JOIN Flow ON Flow.DocumentID = BaseDocument.ID\r\n\t\t\tINNER JOIN  FirstFlow ON FirstFlow.DocumentID = BaseDocument.ID\r\n\t\t\tLEFT JOIN [Kama.Aro.Pakna].[pbl].[Department] dep ON dep.ID = FirstFlow.ApplicantOrganID\r\n\t\t\tINNER JOIN org.Individual indi ON indi.ID = request.IndividualID\r\n\t\t\tLEFT JOIN [emp].[EmployeeInfo] info ON info.ID = request.[EmployeeInfoID]\r\n\t\t\tLEFT JOIN [Kama.Aro.Job].[job].[EducationField] ed ON ed.ID = info.[EducationFieldID]\r\n\t\t\tLEFT JOIN org.Department DestinationOrgan ON DestinationOrgan.ID = request.[DestinationOrganID]\r\n\t\t\tLEFT JOIN pbl.DocumentFlow LastFlow ON LastFlow.DocumentID = BaseDocument.ID AND LastFlow.ActionDate IS NULL\r\n\t\t\tLEFT JOIN [Kama.Aro.Organization].org.[Position] LastToPosition ON LastToPosition.ID = LastFlow.ToPositionID\r\n\t\t\tLEFT JOIN [Kama.Aro.Organization].org.Department SourceOrgan ON SourceOrgan.ID = request.SourceOrganID\r\n\t\t\tLEFT JOIN [Kama.Aro.Organization].org.Department Organ ON Organ.ID = FirstFlow.ApplicantOrganID\r\n\t\t\tLEFT JOIN [emp].[UncommonTypeMissionRequest] UncommonTypeMissionRequest ON UncommonTypeMissionRequest.ID = request.UncommonTypeMissionRequestID\r\n\t\tWHERE BaseDocument.RemoverPositionID IS NULL\r\n\t\t\tAND (@UserOrganID = 0x OR dep.HigherPositionNode.IsDescendantOf(@UserOrganNode) = 1)\r\n\t\t\tAND (@OrganID IS NULL OR FirstFlow.ApplicantOrganID = @OrganID)\r\n\t\t\tAND (@TrackingCode IS NULL OR BaseDocument.TrackingCode = @TrackingCode)\r\n\t\t\tAND @ActionState IN (1, 2, 3, 10)\r\n\t\t\tAND (@ActionState <> 1 OR LastFlow.ToPositionID = @UserPositionID)\r\n\t\t\tAND (@ActionState <> 2 OR (LastFlow.ToPositionID <> @UserPositionID AND LastFlow.SendType = 1 AND LastFlow.ToDocState <> 100))\r\n\t\t\tAND (@ActionState <> 3 OR LastFlow.ToDocState = 100)\r\n\t\t\tAND (@NationalCode IS NULL OR indi.NationalCode = @NationalCode)\r\n\t\t\tAND (@FirstName IS NULL OR indi.FirstName = @FirstName)\r\n\t\t\tAND (@LastName IS NULL OR indi.LastName = @LastName)\r\nGROUP BY request.[ID],\r\n\t\t\trequest.[SourceOrganID],\r\n\t\t\tSourceOrgan.[Name] ,\r\n\t\t\trequest.[OldMissionRequestID],\r\n\t\t\trequest.[EmployeeInfoID], \r\n\t\t\trequest.[DestinationOrganID],\r\n\t\t\tDestinationOrgan.[Name] ,\r\n\r\n\t\t\trequest.[StartDate],\r\n\t\t\trequest.[EndDate],\r\n\t\t\trequest.[MissionType],\r\n\t\t\trequest.[PaymentType],\r\n\t\t\trequest.IndividualID,\r\n\r\n\t\t\trequest.Type,\r\n\t\t\trequest.AgentType,\r\n\t\t\trequest.UncommonTypeMissionRequestID,\r\n\t\t\tUncommonTypeMissionRequest.[Name] ,\r\n\r\n\t\t\tindi.NationalCode,\r\n\t\t\tindi.FirstName,\r\n\t\t\tindi.LastName,\r\n\t\t\tinfo.EmploymentType,\r\n\t\t\tinfo.EducationDegree,\r\n\t\t\tinfo.[EducationFieldID],\r\n\t\t\ted.[Name] ,\r\n\t\t\tinfo.Number ,\r\n\t\t\tFirstFlow.ApplicantOrganID,\r\n\t\t\tFirstFlow.ApplicantOrganName,\r\n\t\t\tBaseDocument.[Type] ,\r\n\t\t\tBaseDocument.TrackingCode,\r\n\t\t\tBaseDocument.Number,\r\n\t\t\tFirstFlow.[Date] ,\r\n\t\t\tlastFlow.ID ,\r\n\t\t\tlastFlow.SendType ,\r\n\t\t lastFlow.ToDocState ,\r\n\t\t\tLastFlow.[Date] ,\r\n\t\t\tLastFlow.ReadDate ,\r\n\t\t\tLastFlow.FromUserID ,\r\n\t\t\tFirstFlow.ApplicantOrganID ,\r\n\t\t\tOrgan.[Name] \r\n\t)\r\n\t, TempCount AS \r\n\t( \r\n\tSELECT COUNT(*) AS Total\r\n\t  \r\n\t\tFROM [emp].[MissionRequest] request\r\n\t\t\tINNER JOIN pbl.BaseDocument BaseDocument on BaseDocument.ID = request.ID\r\n\t\t\tINNER JOIN Flow ON Flow.DocumentID = BaseDocument.ID\r\n\t\t\tINNER JOIN  FirstFlow ON FirstFlow.DocumentID = BaseDocument.ID\r\n\t\t\tLEFT JOIN [Kama.Aro.Pakna].[pbl].[Department] dep ON dep.ID = FirstFlow.ApplicantOrganID\r\n\t\t\tINNER JOIN org.Individual indi ON indi.ID = request.IndividualID\r\n\t\t\tLEFT JOIN [emp].[EmployeeInfo] info ON info.ID = request.[EmployeeInfoID]\r\n\t\t\tLEFT JOIN [Kama.Aro.Job].[job].[EducationField] ed ON ed.ID = info.[EducationFieldID]\r\n\t\t\tLEFT JOIN org.Department DestinationOrgan ON DestinationOrgan.ID = request.[DestinationOrganID]\r\n\t\t\tLEFT JOIN pbl.DocumentFlow LastFlow ON LastFlow.DocumentID = BaseDocument.ID AND LastFlow.ActionDate IS NULL\r\n\t\t\tLEFT JOIN [Kama.Aro.Organization].org.[Position] LastToPosition ON LastToPosition.ID = LastFlow.ToPositionID\r\n\t\t\tLEFT JOIN [Kama.Aro.Organization].org.Department SourceOrgan ON SourceOrgan.ID = request.SourceOrganID\r\n\t\t\tLEFT JOIN [Kama.Aro.Organization].org.Department Organ ON Organ.ID = FirstFlow.ApplicantOrganID\r\n\t\t\tLEFT JOIN [emp].[UncommonTypeMissionRequest] UncommonTypeMissionRequest ON UncommonTypeMissionRequest.ID = request.UncommonTypeMissionRequestID\r\n\t\tWHERE BaseDocument.RemoverPositionID IS NULL\r\n\t\t\tAND (@UserOrganID = 0x OR dep.HigherPositionNode.IsDescendantOf(@UserOrganNode) = 1)\r\n\t\t\tAND (@OrganID IS NULL OR FirstFlow.ApplicantOrganID = @OrganID)\r\n\t\t\tAND (@TrackingCode IS NULL OR BaseDocument.TrackingCode = @TrackingCode)\r\n\t\t\tAND @ActionState IN (1, 2, 3, 10)\r\n\t\t\tAND (@ActionState <> 1 OR LastFlow.ToPositionID = @UserPositionID)\r\n\t\t\tAND (@ActionState <> 2 OR (LastFlow.ToPositionID <> @UserPositionID AND LastFlow.SendType = 1 AND LastFlow.ToDocState <> 100))\r\n\t\t\tAND (@ActionState <> 3 OR LastFlow.ToDocState = 100)\r\n\t\t\tAND (@NationalCode IS NULL OR indi.NationalCode = @NationalCode)\r\n\t\t\tAND (@FirstName IS NULL OR indi.FirstName = @FirstName)\r\n\t\t\tAND (@LastName IS NULL OR indi.LastName = @LastName)\r\nGROUP BY request.[ID],\r\n\t\t\trequest.[SourceOrganID],\r\n\t\t\tSourceOrgan.[Name] ,\r\n\t\t\trequest.[OldMissionRequestID],\r\n\t\t\trequest.[EmployeeInfoID], \r\n\t\t\trequest.[DestinationOrganID],\r\n\t\t\tDestinationOrgan.[Name] ,\r\n\r\n\t\t\trequest.[StartDate],\r\n\t\t\trequest.[EndDate],\r\n\t\t\trequest.[MissionType],\r\n\t\t\trequest.[PaymentType],\r\n\t\t\trequest.IndividualID,\r\n\r\n\t\t\trequest.Type,\r\n\t\t\trequest.AgentType,\r\n\t\t\trequest.UncommonTypeMissionRequestID,\r\n\t\t\tUncommonTypeMissionRequest.[Name] ,\r\n\r\n\t\t\tindi.NationalCode,\r\n\t\t\tindi.FirstName,\r\n\t\t\tindi.LastName,\r\n\t\t\tinfo.EmploymentType,\r\n\t\t\tinfo.EducationDegree,\r\n\t\t\tinfo.[EducationFieldID],\r\n\t\t\ted.[Name] ,\r\n\t\t\tinfo.Number ,\r\n\t\t\tFirstFlow.ApplicantOrganID,\r\n\t\t\tFirstFlow.ApplicantOrganName,\r\n\t\t\tBaseDocument.[Type] ,\r\n\t\t\tBaseDocument.TrackingCode,\r\n\t\t\tBaseDocument.Number,\r\n\t\t\tFirstFlow.[Date] ,\r\n\t\t\tlastFlow.ID ,\r\n\t\t\tlastFlow.SendType ,\r\n\t\t lastFlow.ToDocState ,\r\n\t\t\tLastFlow.[Date] ,\r\n\t\t\tLastFlow.ReadDate ,\r\n\t\t\tLastFlow.FromUserID ,\r\n\t\t\tFirstFlow.ApplicantOrganID ,\r\n\t\t\tOrgan.[Name] \r\n\t)\r\n\r\n\tSELECT * FROM MainSelect, TempCount\t\t\t\t\t\t\r\n\tORDER BY ID\r\n\tOFFSET ((@PageIndex - 1) * @PageSize) ROWS FETCH NEXT @PageSize ROWS ONLY\r\n\tOPTION (RECOMPILE);\r\nEND";

//var body = """
//BEGIN
//    IF @Id < 0
//        RETURN 1;

//    IF @Id = 0
//        RETURN;

//    SELECT @Id;

//    RETURN 0;
//END
//""";

//var rewriter = new SqlReturnStatementRewriter();

//var results = rewriter.Rewrite(body);

//Console.WriteLine(results);

var parser = new SqlScriptParser();

var result = parser.Parse(new SqlInput
{
    Script = """
        SELECT *
        FROM dbo.Products
        WHERE CategoryId = @CategoryId
          AND Name = @ProductName;
        """,

    AdditionalParameterDefinitions = """
        @CategoryId INT,
        @ProductName NVARCHAR(100)
        """
});
Print(result,"Test 1");


var result1 = parser.Parse(new SqlInput
{
    Script = """
        CREATE OR ALTER PROCEDURE dbo.GetProducts
            @CategoryId INT
        AS
        BEGIN
            DECLARE @LocalCategoryId INT = @CategoryId;

            SELECT *
            FROM dbo.Products
            WHERE CategoryId = @LocalCategoryId
              AND Name = @ProductName;
        END
        """,

    AdditionalParameterDefinitions = """
         
        @ProductName NVARCHAR(100)
        """
});
Print(result1, "Test 2");
var result2 = parser.Parse(new SqlInput
{
    Script = """
        USE [Zare.Assistant]
        GO
        IF OBJECT_ID('[Authentication].GetUsers') IS NOT NULL
            DROP PROCEDURE [Authentication].GetUsers
        GO 
        create OR aLTER Proc [Authentication].GetUsers
        @UserId INT,
        @UserName nvarchar(200),
        @Password nvarchar(200),
        @PageSize INT,
        @PageIndex INT
        AS
        SELECT  [Id]
              ,[UserName]
              ,[PasswordHash]
              ,[IsActive]
              ,[CreatedAtUtc]
              ,[SecurityStamp]
              ,[PasswordExpireDate]
              ,[Email]
          FROM [Zare.Assistant].[Authentication].[Users]
          where (@UserId is null or @UserId=ID)
          AND (@Password is null or @Password=PasswordHash)
          AND (@UserName is null OR UserName like '%'+@UserName+'%')
          ORDER BY ID desc 
        	OFFSET ((@PageIndex - 1) * @PageSize) ROWS FETCH NEXT @PageSize ROWS ONLY;
        
        
        """
});
Print(result2, "Test 3");
var result4 = parser.Parse(new SqlInput
{
    Script = """
                CREATE OR ALTER PROCEDURE dbo.TestNestedDynamicReturn
            @Id INT
        AS
        BEGIN
            SET NOCOUNT ON;

            IF @Id < 0
                RETURN 10;

            EXEC sys.sp_executesql
                N'IF @Id = 0 RETURN 20;',
                N'@Id INT',
                @Id = @Id;

            RETURN 30;
        END
        
        """
});
Print(result4, "Test 3");
var result3 = parser.Parse(new SqlInput
{
    Script = query
});
Print(result3, "Test 4");
//Console.WriteLine($"resultValid: {result.IsValid}");
//Console.WriteLine($"resultType: {result.InputType}");
//Console.WriteLine(result.SqlBody);
//Console.WriteLine(result); 
//Console.WriteLine($"result1Valid: {result1.IsValid}");
//Console.WriteLine($"result1Type: {result1.InputType}");
//Console.WriteLine(result1.SqlBody);
//Console.WriteLine(result1);

//Console.WriteLine($"result1Valid: {result4.IsValid}");
//Console.WriteLine($"result1Type: {result4.InputType}");
//Console.WriteLine(result1.SqlBody);
//Console.WriteLine(result1);
Console.ReadKey();

  void Print(SqlParseResult sqlParseResult,string title)
{  
    
    if(sqlParseResult.InputType== SqlInputType.StoredProcedure)
    {
        var generator = new StoredProcedureDynamicSqlGenerator();
        var dynamicProcedure = generator.Generate(sqlParseResult);

        Console.WriteLine(dynamicProcedure);
    }
    else
    {
        var generator = new StoredProcedureDynamicSqlGeneratorOld();
        var dynamicProcedure = generator.Generate(sqlParseResult);

        Console.WriteLine(dynamicProcedure);

    }
   
    //Console.WriteLine("Results For " + title);
    //Console.WriteLine($"Valid: {sqlParseResult.IsValid}");
    //Console.WriteLine($"Type: {sqlParseResult.InputType}");
    //Console.WriteLine("Local Variables:");

    //foreach (var variable in sqlParseResult.VariableDiscovery!.LocalVariables)
    //{
    //    Console.WriteLine($"{variable.Name} - {variable.DataType}");
    //}

    //Console.WriteLine("Unresolved Variables:");

    //foreach (var variable in sqlParseResult.VariableDiscovery.UnresolvedVariables)
    //{
    //    Console.WriteLine(variable);
    //}

    //foreach (var parameter in sqlParseResult.AdditionalParameters)
    //{
    //    Console.WriteLine($"{parameter.Name} - {parameter.DataType}");
    //}
    //Console.WriteLine(sqlParseResult.SqlBody);


    //if (!sqlParseResult.IsValid ||
    //sqlParseResult.ParameterResolution is not { IsValid: true })
    //{
    //    throw new InvalidOperationException("SQL parsing or parameter validation failed.");
    //}

    //var generator = new DynamicSqlGenerator();

    //var generated = generator.Generate(
    //    sqlParseResult.SqlBody,
    //    sqlParseResult.ParameterResolution.Parameters);

    //Console.WriteLine(generated.Sql);
}
