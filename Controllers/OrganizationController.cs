using ErJobPortal.Models;
using ErJobPortal.Repositories;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ErJobPortal.Controllers
{
    public class OrganizationController : Controller
    {
        private readonly IConfiguration _configuration;
        private readonly AccountRepository _repository;
        private readonly IWebHostEnvironment _environment;
        private readonly OrgQuestionBankRepository _questionBankRepository;


        public OrganizationController(
            IConfiguration configuration,
            AccountRepository repository,
            IWebHostEnvironment environment,
            OrgQuestionBankRepository questionBankRepository)
        {
            _configuration = configuration;
            _repository = repository;
            _environment = environment;
            _questionBankRepository = questionBankRepository;
        }

        // =========================================================
        // GET LOGGED-IN ORGANIZATION CODE
        // =========================================================

        private string? GetOrganizationCode()
        {
            int? orgId = HttpContext.Session.GetInt32("OrgID");

            if (orgId == null || orgId <= 0)
                return null;

            var organization = _repository.GetOrganizationRegistrationDetails(orgId.Value);
            if (organization == null || organization.Value.RegDate == null)
                return null;

            return "OR" + organization.Value.RegDate.Value.ToString("ddMMyy") + organization.Value.OrganizationID.ToString("D2");
        }

        // =========================================================
        // VALIDATE ORGANIZATION CODE
        // =========================================================

        private bool IsValidOrganizationCode(string? id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return false;

            string? organizationCode = GetOrganizationCode();
            return !string.IsNullOrWhiteSpace(organizationCode) && string.Equals(id, organizationCode, StringComparison.OrdinalIgnoreCase);
        }

        // =========================================================
        // DASHBOARD
        // =========================================================

        [HttpGet]
        [Route("Organization/Dashboard/{id?}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public IActionResult Dashboard(string? id)
        {
            // =====================================================
            // GET ORGANIZATION ID FROM SESSION
            // =====================================================

            int? orgId = HttpContext.Session.GetInt32("OrgID");

            if (orgId == null)
            {
                return RedirectToAction(
                    "OrganizationLogin",
                    "Account");
            }

            // =====================================================
            // GET ORGANIZATION REGISTRATION DETAILS
            // =====================================================

            var organization =
                _repository.GetOrganizationRegistrationDetails(
                    orgId.Value);

            if (organization == null)
            {
                return NotFound(
                    "Organization registration not found.");
            }

            // =====================================================
            // CHECK REGISTRATION DATE
            // =====================================================

            if (organization.Value.RegDate == null)
            {
                return BadRequest(
                    "Organization Registration Date is missing.");
            }

            // =====================================================
            // CREATE ORGANIZATION CODE
            //
            // Example:
            // RegDate = 26/07/2026
            // nID     = 1
            //
            // Result = OR26072601
            // =====================================================

            string organizationCode =
                "OR" +
                organization.Value.RegDate.Value
                    .ToString("ddMMyy") +
                organization.Value.OrganizationID
                    .ToString("D2");

            // =====================================================
            // IF ID IS NOT PRESENT
            // REDIRECT TO CODE URL
            // =====================================================

            if (string.IsNullOrEmpty(id))
            {
                return RedirectToAction(
                    "Dashboard",
                    "Organization",
                    new
                    {
                        id = organizationCode
                    });
            }

            // =====================================================
            // CHECK ORGANIZATION CODE
            // =====================================================

            if (!string.Equals(
                    id,
                    organizationCode,
                    StringComparison.OrdinalIgnoreCase))
            {
                return NotFound();
            }

            // =====================================================
            // SESSION DATA
            // =====================================================

            ViewBag.OrgID =
                orgId.Value;

            ViewBag.OrgName =
                HttpContext.Session.GetString("OrgName");

            ViewBag.OrgEmail =
                HttpContext.Session.GetString("OrgEmail");

            ViewBag.OrgCode = organizationCode;

            // =====================================================
            // DASHBOARD COUNTS
            // =====================================================

            int traineeRegistrationCount = 0;
            int organizationRegistrationCount = 0;

            int internshipEligibleCount = 0;

            List<int> monthlyCandidateRegistrations =
                Enumerable.Repeat(0, 12).ToList();

            List<OrganizationChartViewModel> areaChartData =
    new List<OrganizationChartViewModel>();

            List<OrganizationChartViewModel> barChartData =
                new List<OrganizationChartViewModel>();

            string connectionString =
                _configuration.GetConnectionString(
                    "DefaultConnection");

            using (SqlConnection con =
                   new SqlConnection(connectionString))
            {
                con.Open();

                // =================================================
                // TOTAL CANDIDATE & ORGANIZATION COUNT
                // =================================================

                string query = @"
        SELECT
            (SELECT COUNT(nID)
             FROM tblCandidateRegister)
                AS CandidateCount,

            (SELECT COUNT(nID)
             FROM tblOrgRegistration)
                AS OrganizationCount;";

                using (SqlCommand cmd =
                       new SqlCommand(query, con))
                using (SqlDataReader dr =
                       cmd.ExecuteReader())
                {
                    if (dr.Read())
                    {
                        traineeRegistrationCount =
                            Convert.ToInt32(
                                dr["CandidateCount"]);

                        organizationRegistrationCount =
                            Convert.ToInt32(
                                dr["OrganizationCount"]);
                    }
                }

                // =================================================
                // INTERNSHIP ELIGIBLE CANDIDATES
                // =================================================

                string eligibleQuery = @"
        SELECT COUNT(nID)
        FROM tblCandidateRegister
        WHERE ISNULL(nBit, 1) = 1;";

                using (SqlCommand cmd =
                       new SqlCommand(
                           eligibleQuery,
                           con))
                {
                    object result =
                        cmd.ExecuteScalar();

                    if (result != null &&
                        result != DBNull.Value)
                    {
                        internshipEligibleCount =
                            Convert.ToInt32(result);
                    }
                }

                // =================================================
                // MONTHLY CANDIDATE REGISTRATIONS
                // =================================================

                string monthlyQuery = @"
        SELECT
            MONTH(RegDate)
                AS RegistrationMonth,

            COUNT(nID)
                AS RegistrationCount

        FROM tblCandidateRegister

        WHERE YEAR(RegDate) =
              YEAR(GETDATE())

        GROUP BY
            MONTH(RegDate)

        ORDER BY
            MONTH(RegDate);";

                using (SqlCommand cmd =
                       new SqlCommand(
                           monthlyQuery,
                           con))
                using (SqlDataReader dr =
                       cmd.ExecuteReader())
                {
                    while (dr.Read())
                    {
                        int month =
                            Convert.ToInt32(
                                dr["RegistrationMonth"]);

                        int count =
                            Convert.ToInt32(
                                dr["RegistrationCount"]);

                        if (month >= 1 &&
                            month <= 12)
                        {
                            monthlyCandidateRegistrations[
                                month - 1] = count;
                        }
                    }
                }
                // =====================================================
                // GET ORGANIZATION POSTS FOR DASHBOARD
                // =====================================================

                List<OrgPostM> organizationPosts =
                    new List<OrgPostM>();

                using (SqlCommand cmd =
                       new SqlCommand(
                           "SP_GetOrganizationDashboardPosts",
                           con))
                {
                    cmd.CommandType =
                        CommandType.StoredProcedure;

                    cmd.Parameters.AddWithValue(
                        "@nOrgID",
                        orgId.Value);

                    using (SqlDataReader dr =
                           cmd.ExecuteReader())
                    {
                        while (dr.Read())
                        {
                            OrgPostM post =
                                new OrgPostM();

                            post.nID =
                                dr["nID"] != DBNull.Value
                                ? Convert.ToInt32(dr["nID"])
                                : 0;

                            post.nOrgID =
                                dr["nOrgID"] != DBNull.Value
                                ? Convert.ToInt32(dr["nOrgID"])
                                : 0;

                            post.nPositionID =
                                dr["nPositionID"] != DBNull.Value
                                ? Convert.ToInt32(dr["nPositionID"])
                                : 0;

                            post.dRegisterDate =
                                dr["dRegisterDate"] != DBNull.Value
                                ? Convert.ToDateTime(
                                    dr["dRegisterDate"])
                                : null;

                            post.nBit =
                                dr["nBit"] != DBNull.Value &&
                                Convert.ToBoolean(
                                    dr["nBit"]);

                            post.sPositionName =
                                dr["sPositionName"] != DBNull.Value
                                ? dr["sPositionName"].ToString()
                                : string.Empty;

                            post.AppliedTraineeCount =
                                dr["AppliedTraineeCount"] != DBNull.Value
                                ? Convert.ToInt32(
                                    dr["AppliedTraineeCount"])
                                : 0;

                            organizationPosts.Add(post);
                        }
                    }
                    ViewBag.OrganizationPosts =
    organizationPosts;


                    // =====================================================
                    // ELIGIBLE TRAINEE CHART
                    // =====================================================

                    List<OrgPostM> posts =
      new List<OrgPostM>();

                    using (SqlCommand chartCmd =
                           new SqlCommand(
                               "SP_GetOrgPostsWithMatchingTraineeCount",
                               con))
                    {
                        chartCmd.CommandType =
                            CommandType.StoredProcedure;

                        chartCmd.Parameters.AddWithValue(
                            "@nOrgID",
                            orgId.Value);

                        using (SqlDataReader dr =
                               chartCmd.ExecuteReader())
                        {
                            while (dr.Read())
                            {
                                OrgPostM item =
                                    new OrgPostM();

                                item.nID =
                                    dr["nID"] == DBNull.Value
                                    ? 0
                                    : Convert.ToInt32(
                                        dr["nID"]);

                                item.MatchingTraineeCount =
                                    dr["MatchingTraineeCount"] == DBNull.Value
                                    ? 0
                                    : Convert.ToInt32(
                                        dr["MatchingTraineeCount"]);

                                item.dRegisterDate =
                                    dr["dRegisterDate"] == DBNull.Value
                                    ? null
                                    : Convert.ToDateTime(
                                        dr["dRegisterDate"]);

                                item.nOrgID =
                                    dr["nOrgID"] == DBNull.Value
                                    ? orgId.Value
                                    : Convert.ToInt32(
                                        dr["nOrgID"]);

                                posts.Add(item);
                            }
                        }
                    }


                    // =====================================================
                    // CONVERT TO CHART DATA
                    // =====================================================

                    areaChartData =
                        posts
                            .Where(x =>
                                x.dRegisterDate.HasValue)
                            .GroupBy(x => new
                            {
                                Year =
                                    x.dRegisterDate.Value.Year,

                                Month =
                                    x.dRegisterDate.Value.Month
                            })
                            .Select(g =>
                                new OrganizationChartViewModel
                                {
                                    PostYear =
                                        g.Key.Year,

                                    PostMonth =
                                        g.Key.Month,

                                    TotalEligibleTrainees =
                                        g.Sum(x =>
                                            x.MatchingTraineeCount)
                                })
                            .OrderBy(x => x.PostYear)
                            .ThenBy(x => x.PostMonth)
                            .ToList();


                    // =====================================================
                    // CANDIDATE REGISTRATION CHART
                    // =====================================================

                    barChartData =
                        GetBarChartData();
                }
                // =====================================================
                // GET APPLIED TRAINEES POST DATA FOR DASHBOARD
                // =====================================================

                List<OrgPostM> appliedTraineePosts = new List<OrgPostM>();

                using (SqlCommand cmd = new SqlCommand("SP_BrowseTRApplyForAllPost", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;

                    cmd.Parameters.Add("@OrganizationID", SqlDbType.Int)
                                  .Value = orgId.Value;

                    using (SqlDataReader dr = cmd.ExecuteReader())
                    {
                        while (dr.Read())
                        {
                            OrgPostM item = new OrgPostM();

                            // Post ID
                            item.nID = dr["PostId"] != DBNull.Value
                                ? Convert.ToInt32(dr["PostId"])
                                : 0;

                            // Position ID
                            item.nPositionID = dr["PositionId"] != DBNull.Value
                                ? Convert.ToInt32(dr["PositionId"])
                                : 0;

                            // Position Name
                            item.sPositionName = dr["PositionName"] != DBNull.Value
                                ? dr["PositionName"].ToString()
                                : string.Empty;

                            // Applied Trainee Count
                            item.MatchingTraineeCount =
                                dr["CandidateCount"] != DBNull.Value
                                    ? Convert.ToInt32(dr["CandidateCount"])
                                    : 0;

                            // Post Creation Date
                            item.dStartDate =
                                dr["PostCreationDate"] != DBNull.Value
                                    ? Convert.ToDateTime(dr["PostCreationDate"])
                                    : (DateTime?)null;

                            // Organization ID
                            item.nOrgID = orgId.Value;

                            appliedTraineePosts.Add(item);
                        }
                    }
                }

                ViewBag.TraineesApplied =
appliedTraineePosts.Sum(x => x.MatchingTraineeCount);
                ViewBag.AppliedTraineePosts = appliedTraineePosts;
            }

            // =====================================================
            // GET TRAINEES
            // =====================================================

            List<SATraineeListM> trainees =
                _repository.GetAllTrainees();

            // =====================================================
            // GET ORGANIZATIONS
            // =====================================================

            List<OrganizationUser> organizations =
                _repository.GetAllOrganizationList();

            // =====================================================
            // SEND DATA TO VIEW
            // =====================================================

            ViewBag.TraineeRegistrationCount =
                traineeRegistrationCount;

            ViewBag.OrganizationRegistrationCount =
                organizationRegistrationCount;

            ViewBag.Trainees =
                trainees;

            ViewBag.Organizations =
                organizations;

            ViewBag.InternshipEligibleCount =
                internshipEligibleCount;

            ViewBag.MonthlyCandidateRegistrations =
                monthlyCandidateRegistrations;

            ViewBag.AreaChartData =
    areaChartData;

            ViewBag.BarChartData =
                barChartData;

            // =====================================================
            // RETURN VIEW
            // =====================================================

            return View();
        }

        [HttpGet]
        public IActionResult CreatePost()
        {
            return View();
        }

        // ==========================================
        // CANDIDATE LIST
        // ==========================================
        [HttpGet]
        [Route("Organization/TraineeList/{id}")]
        public IActionResult TraineeList(string id)
        {
            if (!IsValidOrganizationCode(id))
                return NotFound();

            ViewBag.OrgCode = id;

            List<SATraineeListM> trainees = _repository.GetSATraineeList();

            return View(trainees);
        }

        // ==========================================
        // ORGANIZATION LIST
        // ==========================================
        // Organization List
        [HttpGet]
        [Route("Organization/OrgList/{id}")]
        public IActionResult OrgList(string id)
        {
            if (!IsValidOrganizationCode(id))
                return NotFound();

            ViewBag.OrgCode = id;

            List<OrganizationUser> organization =
                _repository.GetAllOrganizationList();

            return View(organization);
        }


        //Sanidhya 4-11-2026

        [HttpGet]
        public IActionResult TPOListByCollege(int collegeCode)
        {
            var tpos = _repository.GetTPOListByCollege(collegeCode);

            ViewBag.CollegeCode = collegeCode;

            return View(tpos);
        }
        //End Sanidhya 4-11-2026

        // =========================================================
        // EDIT PROFILE - GET
        // =========================================================

        //khushi 28-10
        [HttpGet]
        [Route("Organization/EditProfile/{id}")]
        public IActionResult EditProfile(string id)
        {
            int? orgId = HttpContext.Session.GetInt32("OrgID");

            if (orgId == null)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }

            // Validate Organization Code
            if (!IsValidOrganizationCode(id))
            {
                return NotFound();
            }

            OrgProfile model = new OrgProfile
            {
                nOrgID = orgId.Value
            };

            string connectionString = _configuration.GetConnectionString("DefaultConnection")!;

            using (SqlConnection cn = new SqlConnection(connectionString))
            {
                using (SqlCommand cmd = new SqlCommand("SP_GetOrganizationProfile", cn))
                {
                    cmd.CommandType = CommandType.StoredProcedure;

                    cmd.Parameters.Add("@nOrgID", SqlDbType.Int).Value = orgId.Value;

                    cn.Open();

                    using (SqlDataReader dr = cmd.ExecuteReader())
                    {
                        if (dr.Read())
                        {
                            model.nID = dr["nID"] != DBNull.Value ? Convert.ToInt32(dr["nID"]) : 0;

                            model.nOrgID = dr["nOrgID"] != DBNull.Value ? Convert.ToInt32(dr["nOrgID"]) : orgId.Value;

                            model.sOrganizationName =
                                dr["sOrgName"] != DBNull.Value
                                    ? dr["sOrgName"].ToString()!
                                    : string.Empty;

                            model.sOrganizationEmail =
                                dr["sEmail"] != DBNull.Value
                                    ? dr["sEmail"].ToString()!
                                    : string.Empty;

                            model.sMobile =
                                dr["sMobile"] != DBNull.Value
                                    ? dr["sMobile"].ToString()!
                                    : string.Empty;

                            model.sDesignation =
                                dr["sDesignation"] != DBNull.Value
                                    ? dr["sDesignation"].ToString()!
                                    : string.Empty;

                            model.dDateOfBirth =
                                dr["dDateOfBirth"] != DBNull.Value
                                    ? Convert.ToDateTime(dr["dDateOfBirth"])
                                    : null;

                            model.sCompanyLogo =
                                dr["sCompanyLogo"] != DBNull.Value
                                    ? dr["sCompanyLogo"].ToString()!
                                    : string.Empty;

                            model.sCompanyAddress =
                                dr["sCompanyAddress"] != DBNull.Value
                                    ? dr["sCompanyAddress"].ToString()!
                                    : string.Empty;

                            model.nEstablishmentYear =
                                dr["nEstablishmentYear"] != DBNull.Value
                                    ? Convert.ToInt32(dr["nEstablishmentYear"])
                                    : 0;

                            model.sGSTNo =
                                dr["sGSTNo"] != DBNull.Value
                                    ? dr["sGSTNo"].ToString()!
                                    : string.Empty;

                            model.sCINNo =
                                dr["sCINNo"] != DBNull.Value
                                    ? dr["sCINNo"].ToString()!
                                    : string.Empty;

                            model.nEmployeeStrength =
                                dr["nEmployeeStrength"] != DBNull.Value
                                    ? dr["nEmployeeStrength"].ToString()!
                                    : string.Empty;

                            model.dCreatedDate =
                                dr["dCreatedDate"] != DBNull.Value
                                    ? Convert.ToDateTime(dr["dCreatedDate"])
                                    : DateTime.MinValue;

                            model.dModifiedDate =
                                dr["dModifiedDate"] != DBNull.Value
                                    ? Convert.ToDateTime(dr["dModifiedDate"])
                                    : null;

                            model.nBit =
                                dr["nBit"] != DBNull.Value &&
                                Convert.ToBoolean(dr["nBit"]);

                            model.nSABit =
                                dr["nSABit"] != DBNull.Value
                                    ? Convert.ToBoolean(dr["nSABit"])
                                    : null;
                        }
                    }
                }
            }

            // Send ID to View
            ViewBag.OrgCode = id;
            ViewBag.OrgID = orgId.Value;
            ViewBag.OrgName =
                HttpContext.Session.GetString("OrgName");
            ViewBag.OrgEmail =
                HttpContext.Session.GetString("OrgEmail");

            return View(model);
        }

        // khushi 08-10
        [HttpGet]
        public IActionResult ViewOrgPost(int id, string source = "PostDetails")
        {
            int? orgID = HttpContext.Session.GetInt32("OrgID");

            if (!orgID.HasValue)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }

            var post = _repository.GetOrganizationPostById(id, orgID.Value);

            if (post == null)
            {
                return NotFound();
            }

            ViewBag.PostSource = source;

            List<int> postIds;

            // 1. PostDetails
            if (source == "PostDetails")
            {
                postIds = _repository
                    .GetOrgPostsWithMatchingTraineeCount(orgID.Value)
                    .Select(x => x.nID)
                    .Where(x => x > 0)
                    .Distinct()
                    .ToList();
            }
            // 2. Applied Trainees
            else if (source == "AppliedTrainees")
            {
                postIds = _repository
                    .GetAppliedTraineePostIds(orgID.Value);
            }
            // 3. Previous Posts
            else if (source == "PreviousPosts")
            {
                postIds = _repository
                    .GetOrganizationPreviousPostIds(orgID.Value);
            }
            else
            {
                postIds = new List<int>();
            }

            int currentIndex = postIds.IndexOf(id);

            int? previousPostId = null;
            int? nextPostId = null;

            if (currentIndex > 0)
            {
                previousPostId = postIds[currentIndex - 1];
            }

            if (currentIndex >= 0 && currentIndex < postIds.Count - 1)
            {
                nextPostId = postIds[currentIndex + 1];
            }

            ViewBag.PreviousPostId = previousPostId;
            ViewBag.NextPostId = nextPostId;

            return View(post);
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult EditProfile(
OrgProfile model,
IFormFile? CompanyLogo)
        {
            // =====================================================
            // ORGANIZATION SESSION
            // =====================================================

            int? orgId =
                HttpContext.Session.GetInt32("OrgID");

            if (orgId == null || orgId <= 0)
            {
                return RedirectToAction(
                    "OrganizationLogin",
                    "Account"
                );
            }


            // =====================================================
            // SET ORGANIZATION ID
            // =====================================================

            model.nOrgID = orgId.Value;


            // =====================================================
            // MODEL VALIDATION
            // =====================================================

            if (!ModelState.IsValid)
            {
                return View(model);
            }


            // =====================================================
            // CONNECTION STRING
            // =====================================================

            string connectionString =
                _configuration.GetConnectionString(
                    "DefaultConnection"
                )!;


            // =====================================================
            // EXISTING LOGO
            // =====================================================

            string logoPath =
                model.sCompanyLogo ?? string.Empty;


            // =====================================================
            // COMPANY LOGO UPLOAD
            // =====================================================

            if (CompanyLogo != null &&
                CompanyLogo.Length > 0)
            {
                // =============================================
                // wwwroot/uploads/organization
                // =============================================

                string uploadsFolder =
                    Path.Combine(
                        Directory.GetCurrentDirectory(),
                        "wwwroot",
                        "uploads",
                        "organization"
                    );


                // =============================================
                // CREATE FOLDER IF NOT EXISTS
                // =============================================

                if (!Directory.Exists(uploadsFolder))
                {
                    Directory.CreateDirectory(
                        uploadsFolder
                    );
                }


                // =============================================
                // FILE EXTENSION
                // =============================================

                string extension =
                    Path.GetExtension(
                        CompanyLogo.FileName
                    ).ToLowerInvariant();


                // =============================================
                // ALLOWED FILE TYPES
                // =============================================

                string[] allowedExtensions =
                {
        ".jpg",
        ".jpeg",
        ".png",
        ".webp"
    };


                if (!allowedExtensions.Contains(extension))
                {
                    ModelState.AddModelError(
                        "CompanyLogo",
                        "Only JPG, JPEG, PNG and WEBP files are allowed."
                    );

                    return View(model);
                }


                // =============================================
                // FILE SIZE - MAX 5 MB
                // =============================================

                if (CompanyLogo.Length >
                    5 * 1024 * 1024)
                {
                    ModelState.AddModelError(
                        "CompanyLogo",
                        "Company logo size cannot exceed 5 MB."
                    );

                    return View(model);
                }


                // =============================================
                // UNIQUE FILE NAME
                // =============================================

                string fileName =
                    Guid.NewGuid().ToString("N")
                    + extension;


                // =============================================
                // COMPLETE FILE PATH
                // =============================================

                string filePath =
                    Path.Combine(
                        uploadsFolder,
                        fileName
                    );


                // =============================================
                // SAVE FILE
                // =============================================

                using (FileStream stream =
                       new FileStream(
                           filePath,
                           FileMode.Create))
                {
                    CompanyLogo.CopyTo(stream);
                }


                // =============================================
                // SAVE FILE NAME
                // =============================================

                logoPath = fileName;
            }


            // =====================================================
            // DATABASE
            // =====================================================

            using (SqlConnection cn =
                   new SqlConnection(connectionString))
            {
                using (SqlCommand cmd =
                       new SqlCommand(
                           "SP_AddOrganizationProfile",
                           cn))
                {
                    cmd.CommandType =
                        CommandType.StoredProcedure;


                    // =============================================
                    // ORGANIZATION ID
                    // =============================================

                    cmd.Parameters.Add(
                        "@nOrgID",
                        SqlDbType.Int
                    ).Value =
                        model.nOrgID;


                    // =============================================
                    // DATE OF BIRTH
                    // =============================================

                    cmd.Parameters.Add(
                        "@dDateOfBirth",
                        SqlDbType.DateTime
                    ).Value =
                        model.dDateOfBirth.HasValue
                            ? model.dDateOfBirth.Value
                            : DBNull.Value;


                    // =============================================
                    // COMPANY LOGO
                    // =============================================

                    cmd.Parameters.Add(
                        "@sCompanyLogo",
                        SqlDbType.NVarChar,
                        500
                    ).Value =
                        string.IsNullOrWhiteSpace(
                            logoPath)
                            ? DBNull.Value
                            : logoPath;


                    // =============================================
                    // COMPANY ADDRESS
                    // =============================================

                    cmd.Parameters.Add(
                        "@sCompanyAddress",
                        SqlDbType.NVarChar,
                        -1
                    ).Value =
                        string.IsNullOrWhiteSpace(
                            model.sCompanyAddress)
                            ? DBNull.Value
                            : model.sCompanyAddress;


                    // =============================================
                    // ESTABLISHMENT YEAR
                    // =============================================

                    cmd.Parameters.Add(
                        "@nEstablishmentYear",
                        SqlDbType.Int
                    ).Value =
                        model.nEstablishmentYear;


                    // =============================================
                    // GST NUMBER
                    // =============================================

                    cmd.Parameters.Add(
                        "@sGSTNo",
                        SqlDbType.NVarChar,
                        50
                    ).Value =
                        string.IsNullOrWhiteSpace(
                            model.sGSTNo)
                            ? DBNull.Value
                            : model.sGSTNo;


                    // =============================================
                    // CIN NUMBER
                    // =============================================

                    cmd.Parameters.Add(
                        "@sCINNo",
                        SqlDbType.NVarChar,
                        50
                    ).Value =
                        string.IsNullOrWhiteSpace(
                            model.sCINNo)
                            ? DBNull.Value
                            : model.sCINNo;


                    // =============================================
                    // EMPLOYEE STRENGTH
                    // =============================================

                    cmd.Parameters.Add(
                        "@nEmployeeStrength",
                        SqlDbType.NVarChar,
                        100
                    ).Value =
                        string.IsNullOrWhiteSpace(
                            model.nEmployeeStrength)
                            ? DBNull.Value
                            : model.nEmployeeStrength;


                    // =============================================
                    // EXECUTE
                    // =============================================

                    cn.Open();

                    cmd.ExecuteNonQuery();
                }
            }


            // =====================================================
            // SUCCESS
            // =====================================================

            TempData["SuccessMessage"] =
                "Organization profile updated successfully.";


            // =====================================================
            // GET ORGANIZATION CODE FROM SESSION
            // =====================================================

            string? orgCode =
                HttpContext.Session.GetString("OrgCode");


            if (!string.IsNullOrWhiteSpace(orgCode))
            {
                return RedirectToAction(
                    "EditProfile"
                //new { id = orgCode }
                );
            }


            return RedirectToAction(
                "EditProfile"
            //new { id = model.nOrgID }
            );
        }


        //        [HttpGet]
        //        [Route("Organization/ViewOrgPost/{id}")]
        //        public IActionResult ViewOrgPost(int id)
        //        {
        //            int? sessionOrgID = HttpContext.Session.GetInt32("OrgID");

        //            if (sessionOrgID == null)
        //            {
        //                return RedirectToAction("OrganizationLogin", "Account");
        //            }

        //            int orgID = sessionOrgID.Value;

        //            OrgPostM? model = null;

        //            string connectionString = _configuration.GetConnectionString("DefaultConnection");

        //            using (SqlConnection con = new SqlConnection(connectionString))
        //            {
        //                using (SqlCommand cmd = new SqlCommand("SP_GetOrganizationPostList", con))
        //                {
        //                    cmd.CommandType = CommandType.StoredProcedure;

        //                    // Same parameter used in your PostDetails
        //                    cmd.Parameters.Add("@nOrgID", SqlDbType.Int).Value = orgID;

        //                    con.Open();

        //                    using (SqlDataReader dr = cmd.ExecuteReader())
        //                    {
        //                        while (dr.Read())
        //                        {
        //                            int postID = Convert.ToInt32(dr["nID"]);

        //                            // Find only the requested post
        //                            if (postID != id)
        //                            {
        //                                continue;
        //                            }

        //                            model = new OrgPostM();

        //                            // =====================================================
        //                            // BASIC
        //                            // =====================================================

        //                            model.nID =
        //                                Convert.ToInt32(dr["nID"]);

        //                            // =====================================================
        //                            // POSITION
        //                            // =====================================================

        //                            model.nPositionID =
        //                                Convert.ToInt32(dr["nPositionID"]);

        //                            model.sPositionName =
        //                                dr["sPositionName"]?.ToString() ?? "";

        //                            // =====================================================
        //                            // REQUIRED TRAINEES
        //                            // =====================================================

        //                            model.nRequiredTrainees =
        //                                Convert.ToInt32(dr["nRequiredTrainees"]);

        //                            // =====================================================
        //                            // GENDER
        //                            // =====================================================

        //                            model.nGenderID =
        //                                Convert.ToInt32(dr["nGenderID"]);

        //                            model.sGenderName =
        //                                dr["sGenderName"]?.ToString() ?? "";

        //                            // =====================================================
        //                            // MINIMUM QUALIFICATION
        //                            // =====================================================

        //                            model.nMinimumQualificationID =
        //                                Convert.ToInt32(
        //                                    dr["nMinimumQualificationID"]);

        //                            model.sMinimumQualificationName =
        //                                dr["sMinimumQualificationName"]?.ToString() ?? "";

        //                            // =====================================================
        //                            // LOCATION
        //                            // =====================================================

        //                            model.sCountryName =
        //     dr["sCountryName"]?.ToString() ?? "";

        //                            model.sStateName =
        //                                dr["sStateName"]?.ToString() ?? "";

        //                            model.nCityName =
        //                                dr["nCityName"]?.ToString() ?? "";

        //                            // =====================================================
        //                            // WORKING HOURS
        //                            // =====================================================

        //                            model.sWorkingHours =
        //                                dr["sWorkingHours"]?.ToString() ?? "";

        //                            // =====================================================
        //                            // INTERNSHIP TYPE
        //                            // =====================================================

        //                            model.nInternshipTypeID =
        //                                Convert.ToInt32(
        //                                    dr["nInternshipTypeID"]);

        //                            model.sInternshipTypeName =
        //                                dr["sInternshipTypeName"]?.ToString() ?? "";

        //                            // =====================================================
        //                            // WORKING SHIFT
        //                            // =====================================================

        //                            model.sWorkingShift =
        //                                dr["sWorkingShift"]?.ToString() ?? "";

        //                            // =====================================================
        //                            // FELLOWSHIP TYPE
        //                            // =====================================================

        //                            model.nInternshipFellowshipTypeID =
        //                                Convert.ToInt32(
        //                                    dr["nInternshipFellowshipTypeID"]);

        //                            model.sInternshipFellowshipTypeName =
        //                                dr["sInternshipFellowshipTypeName"]?.ToString() ?? "";

        //                            // =====================================================
        //                            // TOTAL CHARGES
        //                            // =====================================================

        //                            model.sTotalCharges =
        //                                dr["sTotalCharges"] == DBNull.Value
        //                                    ? null
        //                                    : Convert.ToDecimal(
        //                                        dr["sTotalCharges"]);

        //                            model.sCurrency =
        //                                dr["sCurrency"]?.ToString() ?? "";

        //                            // =====================================================
        //                            // TRAINING
        //                            // =====================================================

        //                            model.nTrainingInvolvedID =
        //                                Convert.ToInt32(
        //                                    dr["nTrainingInvolvedID"]);

        //                            model.sTrainingInvolvedName =
        //                                dr["sTrainingInvolvedName"]?.ToString() ?? "";

        //                            // =====================================================
        //                            // DURATION
        //                            // =====================================================

        //                            model.nInternshipDurationID =
        //                                Convert.ToInt32(
        //                                    dr["nInternshipDurationID"]);

        //                            model.sInternshipDurationName =
        //                                dr["sInternshipDurationName"]?.ToString() ?? "";

        //                            // =====================================================
        //                            // DATES
        //                            // =====================================================

        //                            model.dStartDate =
        //                                Convert.ToDateTime(
        //                                    dr["dStartDate"]);

        //                            model.dCompletionDate =
        //                                Convert.ToDateTime(
        //                                    dr["dCompletionDate"]);

        //                            // =====================================================
        //                            // INTERNSHIP MODE
        //                            // =====================================================

        //                            model.nInternshipModeID =
        //                                Convert.ToInt32(
        //                                    dr["nInternshipModeID"]);

        //                            model.sInternshipModeName =
        //                                dr["sInternshipModeName"]?.ToString() ?? "";

        //                            // =====================================================
        //                            // DIVYANG
        //                            // =====================================================

        //                            model.sDivyang =
        //                                dr["sDivyang"]?.ToString() ?? "";

        //                            // =====================================================
        //                            // LANGUAGE
        //                            // =====================================================

        //                            model.sLanguageKnown =
        //                                dr["sLanguageKnown"]?.ToString() ?? "";

        //                            // =====================================================
        //                            // WORKING DAYS
        //                            // =====================================================

        //                            model.sWorkingDays =
        //                                dr["sWorkingDays"] == DBNull.Value
        //                                    ? ""
        //                                    : dr["sWorkingDays"]?.ToString() ?? "";

        //                            // =====================================================
        //                            // FACILITIES
        //                            // =====================================================

        //                            model.sFacilities =
        //                                dr["sFacilities"] == DBNull.Value
        //                                    ? ""
        //                                    : dr["sFacilities"]?.ToString() ?? "";

        //                            // =====================================================
        //                            // MEDICAL SKILLS
        //                            // =====================================================

        //                            model.sMedicalSkills =
        //                                dr["sMedicalSkills"] == DBNull.Value
        //                                    ? null
        //                                    : dr["sMedicalSkills"]?.ToString();

        //                            // =====================================================
        //                            // TECHNICAL SKILLS
        //                            // =====================================================

        //                            model.sTechnicalSkills =
        //                                dr["sTechnicalSkills"] == DBNull.Value
        //                                    ? null
        //                                    : dr["sTechnicalSkills"]?.ToString();

        //                            // =====================================================
        //                            // NON-TECHNICAL SKILLS
        //                            // =====================================================

        //                            model.sNonTechnicalSkills =
        //                                dr["sNonTechnicalSkills"] == DBNull.Value
        //                                    ? null
        //                                    : dr["sNonTechnicalSkills"]?.ToString();

        //                            // =====================================================
        //                            // SYSTEM
        //                            // =====================================================

        //                            model.dRegisterDate =
        //                                dr["dRegisterDate"] == DBNull.Value
        //                                    ? null
        //                                    : Convert.ToDateTime(
        //                                        dr["dRegisterDate"]);

        //                            model.dModDate =
        //                                dr["dModDate"] == DBNull.Value
        //                                    ? null
        //                                    : Convert.ToDateTime(
        //                                        dr["dModDate"]);

        //                            model.nBit =
        //                                dr["nBit"] != DBNull.Value &&
        //                                Convert.ToBoolean(dr["nBit"]);

        //                            model.nSABit =
        //                                dr["nSABit"] != DBNull.Value &&
        //                                Convert.ToBoolean(dr["nSABit"]);

        //                            model.nOrgID =
        //                                Convert.ToInt32(dr["nOrgID"]);

        //                            break;
        //                        }
        //                    }
        //                }
        //            }

        //            // =====================================================
        //            // POST NOT FOUND
        //            // =====================================================

        //            if (model == null)
        //            {
        //                return NotFound();
        //            }

        //            model.sMedicalSkills = GetSkillNames(
        //    model.sMedicalSkills,
        //    "tblMedicalSkills",
        //    "nMedicalSkillID",
        //    "sMedicalSkillName"
        //);

        //            model.sTechnicalSkills = GetSkillNames(
        //                model.sTechnicalSkills,
        //                "tblTechnicalSkills",
        //                "nTechnicalSkillID",
        //                "sTechnicalSkillName"
        //            );

        //            model.sNonTechnicalSkills = GetSkillNames(
        //                model.sNonTechnicalSkills,
        //                "tblNonTechnicalSkills",
        //                "nNonTechnicalSkillID",
        //                "sNonTechnicalSkillName"
        //            );
        //            // =====================================================
        //            // GET ORGANIZATION LOGO FROM PROFILE
        //            // =====================================================

        //            string? companyLogo = null;

        //            using (SqlConnection cn = new SqlConnection(connectionString))
        //            {
        //                using (SqlCommand cmd = new SqlCommand(
        //                    "SP_GetOrganizationProfile", cn))
        //                {
        //                    cmd.CommandType = CommandType.StoredProcedure;

        //                    cmd.Parameters.Add("@nOrgID", SqlDbType.Int).Value = orgID;

        //                    cn.Open();

        //                    using (SqlDataReader dr = cmd.ExecuteReader())
        //                    {
        //                        if (dr.Read())
        //                        {
        //                            companyLogo =
        //                                dr["sCompanyLogo"] != DBNull.Value
        //                                    ? dr["sCompanyLogo"].ToString()
        //                                    : null;
        //                        }
        //                    }
        //                }
        //            }

        //            ViewBag.CompanyLogo = companyLogo;
        //            ViewBag.OrgID = orgID;
        //            ViewBag.OrgName = HttpContext.Session.GetString("OrgName");
        //            ViewBag.OrgEmail = HttpContext.Session.GetString("OrgEmail");

        //            return View(model);

        //        }


        [Route("Organization/CheckPostColumns")]
        public IActionResult CheckPostColumns()
        {
            string connectionString =
                _configuration.GetConnectionString("DefaultConnection");

            using (SqlConnection con = new SqlConnection(connectionString))
            {
                con.Open();

                string query = @"
            SELECT
                DB_NAME() AS DatabaseName,
                TABLE_SCHEMA,
                TABLE_NAME,
                COLUMN_NAME,
                DATA_TYPE
            FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_NAME = 'tblPost'
            ORDER BY ORDINAL_POSITION";

                using (SqlCommand cmd = new SqlCommand(query, con))
                using (SqlDataReader dr = cmd.ExecuteReader())
                {
                    StringBuilder result = new StringBuilder();

                    while (dr.Read())
                    {
                        result.AppendLine(
                            $"{dr["DatabaseName"]} | " +
                            $"{dr["TABLE_SCHEMA"]}.{dr["TABLE_NAME"]} | " +
                            $"{dr["COLUMN_NAME"]} | " +
                            $"{dr["DATA_TYPE"]}"
                        );
                    }

                    return Content(result.ToString());
                }
            }
        }


        private string GetSkillNames(
string? skillIds,
string tableName,
string idColumn,
string nameColumn)
        {
            if (string.IsNullOrWhiteSpace(skillIds))
                return "";

            string connectionString =
                _configuration.GetConnectionString("DefaultConnection") ?? "";

            if (string.IsNullOrWhiteSpace(connectionString))
                return "";

            List<string> skillNames = new List<string>();

            // Convert "1,2,5" into individual IDs
            string[] ids = skillIds.Split(
                ',',
                StringSplitOptions.RemoveEmptyEntries);

            using (SqlConnection con = new SqlConnection(connectionString))
            {
                string query = $@"
        SELECT {nameColumn}
        FROM {tableName}
        WHERE {idColumn} IN (
            SELECT TRY_CAST(value AS INT)
            FROM STRING_SPLIT(@SkillIds, ',')
        )
        ORDER BY {idColumn}";

                using (SqlCommand cmd = new SqlCommand(query, con))
                {
                    cmd.Parameters.Add("@SkillIds", SqlDbType.VarChar)
                        .Value = skillIds;

                    con.Open();

                    using (SqlDataReader dr = cmd.ExecuteReader())
                    {
                        while (dr.Read())
                        {
                            if (dr[nameColumn] != DBNull.Value)
                            {
                                skillNames.Add(dr[nameColumn].ToString()!);
                            }
                        }
                    }
                }
            }

            return string.Join(", ", skillNames);
        }



        // =========================================================
        // LOGOUT
        // =========================================================

        [HttpGet]
        public IActionResult Logout()
        {
            // Clear all session data
            HttpContext.Session.Clear();

            // Delete session cookie
            Response.Cookies.Delete(".AspNetCore.Session");

            // Prevent browser from caching the previous page
            SetNoCacheHeaders();

            // Go to Home page
            return RedirectToAction(
                "Index",
                "Home");
        }


        // =========================================================
        // NO CACHE
        // =========================================================

        private void SetNoCacheHeaders()
        {
            Response.Headers["Cache-Control"] =
                "no-cache, no-store, must-revalidate";

            Response.Headers["Pragma"] =
                "no-cache";

            Response.Headers["Expires"] =
                "0";
        }



        // =========================================================
        // CANDIDATE CREATE FEEDBACK - GET
        // =========================================================
        [HttpGet]
        [Route("Organization/CreateFeedback/{id}")]
        public IActionResult CreateFeedback(string id)
        {
            // =====================================================
            // GET CANDIDATE ID
            // =====================================================

            int? OrgID =
                HttpContext.Session.GetInt32("OrgID");

            if (OrgID == null || OrgID <= 0)
            {
                return RedirectToAction("CreateFeedback", "Organization");
            }

            CandidateFeedbackViewModel feedback = null;

            string connectionString = _configuration.GetConnectionString("DefaultConnection");

            using (SqlConnection con =
                   new SqlConnection(connectionString))
            {
                con.Open();

                string query = @"
            SELECT
                nID,
                Que1,
                Que2,
                Que3,
                Que4,
                Que5,
                nBit,
                nSABit
            FROM tblSAOrgFeedback
            WHERE nID = 1
              AND ISNULL(nBit, 1) = 1";

                using (SqlCommand cmd =
                       new SqlCommand(query, con))
                {
                    using (SqlDataReader dr =
                           cmd.ExecuteReader())
                    {
                        if (dr.Read())
                        {
                            feedback = new CandidateFeedbackViewModel
                            {
                                nID = Convert.ToInt32(dr["nID"]),

                                Que1 = dr["Que1"] != DBNull.Value
                                    ? dr["Que1"].ToString()
                                    : "",

                                Que2 = dr["Que2"] != DBNull.Value
                                    ? dr["Que2"].ToString()
                                    : "",

                                Que3 = dr["Que3"] != DBNull.Value
                                    ? dr["Que3"].ToString()
                                    : "",

                                Que4 = dr["Que4"] != DBNull.Value
                                    ? dr["Que4"].ToString()
                                    : "",

                                Que5 = dr["Que5"] != DBNull.Value
                                    ? dr["Que5"].ToString()
                                    : "",

                                sQue1 = "",
                                sQue2 = "",
                                sQue3 = "",
                                sQue4 = "",
                                sQue5 = "",

                                nOrgID = OrgID.Value,

                                nBit = dr["nBit"] != DBNull.Value
                                    ? Convert.ToBoolean(dr["nBit"])
                                    : true,

                                nSABit = dr["nSABit"] != DBNull.Value
                                    ? Convert.ToBoolean(dr["nSABit"])
                                    : true
                            };
                        }
                    }
                }
            }

            if (feedback == null)
            {
                return NotFound("Feedback questions not found.");
            }
            ViewBag.OrgCode = id;
            return View(feedback);
        }



        // =========================================================
        // CANDIDATE FEEDBACK - CREATE - POST
        // =========================================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CreateFeedback(
            CandidateFeedbackViewModel model)
        {
            // =====================================================
            // GET CANDIDATE ID FROM SESSION
            // =====================================================

            int? OrgID =
                HttpContext.Session.GetInt32("OrgID");

            if (OrgID == null || OrgID <= 0)
            {
                TempData["Error"] =
    "Organization session expired. Please login again.";

                return RedirectToAction("CreateFeedback", "Organization");
            }

            // =====================================================
            // VALIDATION
            // =====================================================

            if (string.IsNullOrEmpty(model.sQue1))
                ModelState.AddModelError(
                    "sQue1",
                    "Please select an answer.");

            if (string.IsNullOrEmpty(model.sQue2))
                ModelState.AddModelError(
                    "sQue2",
                    "Please select a rating.");

            if (string.IsNullOrEmpty(model.sQue3))
                ModelState.AddModelError(
                    "sQue3",
                    "Please select an answer.");

            if (string.IsNullOrEmpty(model.sQue4))
                ModelState.AddModelError(
                    "sQue4",
                    "Please select an emoji.");

            if (!ModelState.IsValid)
            {
                // IMPORTANT:
                // model is now CandidateFeedbackViewModel,
                // same type required by the View.
                return View(model);
            }

            // =====================================================
            // QUESTION 1
            // =====================================================

            int sQue1;

            if (model.sQue1 == "True")
            {
                sQue1 = 1;
            }
            else if (model.sQue1 == "False")
            {
                sQue1 = 0;
            }
            else
            {
                ModelState.AddModelError(
                    "sQue1",
                    "Invalid answer.");

                return View(model);
            }

            // =====================================================
            // QUESTION 2
            // =====================================================

            if (!int.TryParse(
                model.sQue2,
                out int sQue2))
            {
                ModelState.AddModelError(
                    "sQue2",
                    "Invalid rating.");

                return View(model);
            }

            // =====================================================
            // QUESTION 3
            // =====================================================

            int sQue3;

            if (model.sQue3 == "Yes")
            {
                sQue3 = 1;
            }
            else if (model.sQue3 == "No")
            {
                sQue3 = 0;
            }
            else
            {
                ModelState.AddModelError(
                    "sQue3",
                    "Invalid answer.");

                return View(model);
            }

            // =====================================================
            // QUESTION 4
            // =====================================================

            if (!int.TryParse(
                model.sQue4,
                out int sQue4))
            {
                ModelState.AddModelError(
                    "sQue4",
                    "Invalid emoji rating.");

                return View(model);
            }

            // =====================================================
            // QUESTION 5
            // =====================================================

            string sQue5 =
                model.sQue5 ?? "";

            // =====================================================
            // DATABASE
            // =====================================================

            string connectionString =
                _configuration.GetConnectionString(
                    "DefaultConnection");

            using (SqlConnection con =
                   new SqlConnection(connectionString))
            {
                string query = @"
            INSERT INTO tblOrgFeedback
            (
                sQue1,
                sQue2,
                sQue3,
                sQue4,
                sQue5,
                nAdminID,
                RegDate,
                ModDate,
                nBit,
                nSABit
            )
            VALUES
            (
                @sQue1,
                @sQue2,
                @sQue3,
                @sQue4,
                @sQue5,
                @nAdminID,
                GETDATE(),
                GETDATE(),
                1,
                0
            )";

                using (SqlCommand cmd =
                       new SqlCommand(query, con))
                {
                    cmd.Parameters.Add(
                        "@sQue1",
                        SqlDbType.Int).Value = sQue1;

                    cmd.Parameters.Add(
                        "@sQue2",
                        SqlDbType.Int).Value = sQue2;

                    cmd.Parameters.Add(
                        "@sQue3",
                        SqlDbType.Int).Value = sQue3;

                    cmd.Parameters.Add(
                        "@sQue4",
                        SqlDbType.Int).Value = sQue4;

                    cmd.Parameters.Add(
                        "@sQue5",
                        SqlDbType.NVarChar,
                        200).Value =
                            string.IsNullOrWhiteSpace(sQue5)
                            ? DBNull.Value
                            : sQue5;

                    // Candidate ID
                    cmd.Parameters.Add(
                        "@nAdminID",
                        SqlDbType.Int).Value =
                            OrgID.Value;

                    con.Open();

                    int rows =
                        cmd.ExecuteNonQuery();

                    if (rows <= 0)
                    {
                        TempData["Error"] =
                            "Feedback was not saved.";

                        return View(model);
                    }
                }
            }

            TempData["Success"] = "Feedback submitted successfully.";

            return RedirectToAction(
                "CreateFeedback",
                "Organization");
        }

        // Create Post
        // Create Post
        [HttpGet]
        [Route("Organization/CreatePostNew/{id}")]
        public IActionResult CreatePostNew(string id)
        {
            if (!IsValidOrganizationCode(id))
                return NotFound();

            ViewBag.OrgCode = id;

            return View();
        }

        [HttpPost]
        public IActionResult CreatePostNew(OrgPostM model)
        {
            try
            {
                string? connectionString = _configuration.GetConnectionString("DefaultConnection");
                int? OrgID = HttpContext.Session.GetInt32("OrgID");

                if (OrgID == null || OrgID <= 0)
                {
                    TempData["Error"] = "Organization session expired. Please login again.";
                    return RedirectToAction("CreatePostNew", "Organization");
                }

                if (string.IsNullOrWhiteSpace(connectionString))
                {
                    return Json(new
                    {
                        success = false,
                        message = "Database connection string not found."
                    });
                }
                using SqlConnection con = new SqlConnection(connectionString);
                using SqlCommand cmd = new SqlCommand("SP_CreateOrgPost", con);
                cmd.CommandType = CommandType.StoredProcedure;

                // =====================================================
                // ROLE DETAILS
                // =====================================================

                cmd.Parameters.AddWithValue("@nPositionID", model.nPositionID);
                cmd.Parameters.AddWithValue("@nRequiredTrainees", model.nRequiredTrainees);
                cmd.Parameters.AddWithValue("@nGenderID", model.nGenderID);
                cmd.Parameters.AddWithValue("@nMinimumQualificationID", model.nMinimumQualificationID);

                // =====================================================
                // LOCATION
                // =====================================================

                // COUNTRY NAME
                // Example: India

                cmd.Parameters.AddWithValue("@sCountryName", string.IsNullOrWhiteSpace(model.sCountryName)
                        ? DBNull.Value : model.sCountryName);


                // STATE NAME
                // Example: Maharashtra

                cmd.Parameters.AddWithValue("@sStateName", string.IsNullOrWhiteSpace(model.sStateName)
                        ? DBNull.Value
                        : model.sStateName);


                // CITY NAME
                // Example: Pune

                cmd.Parameters.AddWithValue(
                    "@nCityName",
                    string.IsNullOrWhiteSpace(model.nCityName)
                        ? DBNull.Value
                        : model.nCityName);


                // =====================================================
                // WORKING HOURS
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@sWorkingHours",
                    string.IsNullOrWhiteSpace(model.sWorkingHours)
                        ? DBNull.Value
                        : model.sWorkingHours);


                // =====================================================
                // WORK TERMS
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@nInternshipTypeID",
                    model.nInternshipTypeID);

                cmd.Parameters.AddWithValue(
                    "@sWorkingShift",
                    string.IsNullOrWhiteSpace(model.sWorkingShift)
                        ? DBNull.Value
                        : model.sWorkingShift);

                cmd.Parameters.AddWithValue(
                    "@nInternshipFellowshipTypeID",
                    model.nInternshipFellowshipTypeID);

                //cmd.Parameters.AddWithValue(
                //    "@sTotalCharges",
                //    model.sTotalCharges.HasValue
                //        ? model.sTotalCharges.Value
                //        : DBNull.Value);

                cmd.Parameters.AddWithValue("@sTotalCharges", model.sTotalCharges.HasValue
        ? model.sTotalCharges.Value : 0);

                cmd.Parameters.AddWithValue(
         "@sCurrency",
         string.IsNullOrWhiteSpace(model.sCurrency)
             ? "NA"
             : model.sCurrency.Trim());


                // =====================================================
                // DURATION
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@nTrainingInvolvedID",
                    model.nTrainingInvolvedID);

                cmd.Parameters.AddWithValue(
                    "@nInternshipDurationID",
                    model.nInternshipDurationID);

                cmd.Parameters.AddWithValue(
                    "@dStartDate",
                    model.dStartDate);

                cmd.Parameters.AddWithValue(
                    "@dCompletionDate",
                    model.dCompletionDate);


                // =====================================================
                // MODE
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@nInternshipModeID",
                    model.nInternshipModeID);

                cmd.Parameters.AddWithValue(
                    "@sDivyang",
                    string.IsNullOrWhiteSpace(model.sDivyang)
                        ? DBNull.Value
                        : model.sDivyang);

                cmd.Parameters.AddWithValue(
                    "@sLanguageKnown",
                    string.IsNullOrWhiteSpace(model.sLanguageKnown)
                        ? DBNull.Value
                        : model.sLanguageKnown);


                // =====================================================
                // WORKING DAYS / FACILITIES
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@sWorkingDays",
                    string.IsNullOrWhiteSpace(model.sWorkingDays)
                        ? DBNull.Value
                        : model.sWorkingDays);

                cmd.Parameters.AddWithValue(
                    "@sFacilities",
                    string.IsNullOrWhiteSpace(model.sFacilities)
                        ? DBNull.Value
                        : model.sFacilities);


                // =====================================================
                // SKILLS
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@sMedicalSkills",
                    string.IsNullOrWhiteSpace(model.sMedicalSkills)
                        ? DBNull.Value
                        : model.sMedicalSkills);

                cmd.Parameters.AddWithValue(
                    "@sTechnicalSkills",
                    string.IsNullOrWhiteSpace(model.sTechnicalSkills)
                        ? DBNull.Value
                        : model.sTechnicalSkills);

                cmd.Parameters.AddWithValue(
                    "@sNonTechnicalSkills",
                    string.IsNullOrWhiteSpace(model.sNonTechnicalSkills)
                        ? DBNull.Value
                        : model.sNonTechnicalSkills);


                // =====================================================
                // ORGANIZATION
                // =====================================================

                // TEMPORARY
                // Change this to your logged-in organization session ID.

                cmd.Parameters.AddWithValue(
                    "@nOrgID", OrgID);


                // =====================================================
                // EXECUTE
                // =====================================================

                con.Open();

                object? result = cmd.ExecuteScalar();

                int newPostID =
                    result != null &&
                    result != DBNull.Value
                        ? Convert.ToInt32(result)
                        : 0;


                //return Json(new
                //{
                //    success = true,
                //    message = "Create Post added successfully.",
                //    nID = newPostID
                //});
                return RedirectToAction("ViewOrgPost", "Organization", new { id = newPostID });
            }
            catch (Exception ex)
            {
                return Json(new
                {
                    success = false,
                    message = ex.Message
                });
            }
        }


        // =========================================================
        // COMMON MASTER DATA METHOD
        // =========================================================

        private List<OrgPostM> GetMasterData(string procedureName)
        {
            var list = new List<OrgPostM>();

            string? connectionString =
                _configuration.GetConnectionString("DefaultConnection");

            using (SqlConnection con = new SqlConnection(connectionString))
            using (SqlCommand cmd = new SqlCommand(procedureName, con))
            {
                cmd.CommandType = CommandType.StoredProcedure;

                con.Open();

                using (SqlDataReader dr = cmd.ExecuteReader())
                {
                    while (dr.Read())
                    {
                        list.Add(new OrgPostM
                        {
                            nID = Convert.ToInt32(dr["nID"]),
                            sName = dr["sName"]?.ToString() ?? ""
                        });
                    }
                }
            }

            return list;
        }

        // =========================================================
        // POSITION
        // =========================================================

        [HttpGet]
        public IActionResult GetPosition()
        {
            return Json(GetMasterData("SP_GetPosition"));
        }

        // =========================================================
        // GENDER
        // =========================================================

        [HttpGet]
        public IActionResult GetGender()
        {
            return Json(GetMasterData("SP_GetGender"));
        }

        // =========================================================
        // MINIMUM QUALIFICATION
        // =========================================================

        [HttpGet]
        public IActionResult GetMinimumQualification()
        {
            return Json(GetMasterData("SP_GetMinimumQualification"));
        }

        // =========================================================
        // INTERNSHIP TYPE
        // =========================================================

        [HttpGet]
        public IActionResult GetInternshipType()
        {
            return Json(GetMasterData("SP_GetInternshipType"));
        }

        // =========================================================
        // INTERNSHIP / FELLOWSHIP TYPE
        // =========================================================

        [HttpGet]
        public IActionResult GetInternshipFellowshipType()
        {
            return Json(GetMasterData("SP_GetInternshipFellowshipType"));
        }

        // =========================================================
        // TRAINING INVOLVED
        // =========================================================

        [HttpGet]
        public IActionResult GetTrainingInvolved()
        {
            return Json(GetMasterData("SP_GetTrainingInvolved"));
        }

        // =========================================================
        // INTERNSHIP DURATION
        // =========================================================

        [HttpGet]
        public IActionResult GetInternshipDuration()
        {
            return Json(GetMasterData("SP_GetInternshipDuration"));
        }

        // =========================================================
        // INTERNSHIP MODE
        // =========================================================

        [HttpGet]
        public IActionResult GetInternshipMode()
        {
            return Json(GetMasterData("SP_GetInternshipMode"));
        }
        // =========================================================
        // GET COUNTRIES
        // =========================================================

        [HttpGet]
        public async Task<IActionResult> GetStates(string countryCode)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(countryCode))
                {
                    return BadRequest("Country code is required.");
                }

                countryCode = countryCode.Trim().ToUpperInvariant();

                string url =
                    "https://api.geocoded.me/v2/states" +
                    "?filter[country]=" +
                    Uri.EscapeDataString(countryCode) +
                    "&fields=id,name,countryCode,stateCode" +
                    "&limit=5000";

                using HttpClient client = new HttpClient();

                client.DefaultRequestHeaders.Accept.Clear();
                client.DefaultRequestHeaders.Accept.Add(
                    new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue(
                        "application/json"));

                HttpResponseMessage response =
                    await client.GetAsync(url);

                string json =
                    await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    return StatusCode(
                        (int)response.StatusCode,
                        json);
                }

                var result =
                    JsonSerializer.Deserialize<StateApiResponse>(
                        json,
                        new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        });

                if (result?.Data == null)
                {
                    return Json(new List<State>());
                }

                var states = result.Data
                    .OrderBy(x => x.Name)
                    .Select(x => new
                    {
                        id = x.Id,
                        name = x.Name,
                        countryCode = x.CountryCode,
                        stateCode = x.StateCode
                    })
                    .ToList();

                return Json(states);
            }
            catch (Exception ex)
            {
                return StatusCode(
                    500,
                    "State API Error: " + ex.Message);
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetCountries()
        {
            try
            {
                string url =
                    "https://api.geocoded.me/v2/countries" +
                    "?fields=id,iso2,name" +
                    "&limit=300";

                using HttpClient client = new HttpClient();

                client.DefaultRequestHeaders.Accept.Clear();
                client.DefaultRequestHeaders.Accept.Add(
                    new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue(
                        "application/json"));

                HttpResponseMessage response =
                    await client.GetAsync(url);

                string json =
                    await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    return StatusCode(
                        (int)response.StatusCode,
                        json);
                }

                var result =
                    JsonSerializer.Deserialize<CountryApiResponse>(
                        json,
                        new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        });

                if (result?.Data == null)
                {
                    return Json(new List<Country>());
                }

                var countries = result.Data
                    .OrderBy(x => x.Name)
                    .Select(x => new
                    {
                        id = x.Id,
                        iso2 = x.Iso2,
                        name = x.Name
                    })
                    .ToList();

                return Json(countries);
            }
            catch (Exception ex)
            {
                return StatusCode(
                    500,
                    "Country API Error: " + ex.Message);
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetCities(string countryCode, string stateCode)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(countryCode))
                {
                    return BadRequest("Country code is required.");
                }

                if (string.IsNullOrWhiteSpace(stateCode))
                {
                    return BadRequest("State code is required.");
                }

                countryCode =
                    countryCode.Trim().ToUpperInvariant();

                stateCode =
                    stateCode.Trim().ToUpperInvariant();

                string url =
                    "https://api.geocoded.me/v2/cities" +
                    "?filter[country]=" +
                    Uri.EscapeDataString(countryCode) +
                    "&filter[state]=" +
                    Uri.EscapeDataString(stateCode) +
                    "&fields=id,name,countryCode,stateCode" +
                    "&limit=1000";

                using HttpClient client = new HttpClient();

                client.DefaultRequestHeaders.Accept.Clear();
                client.DefaultRequestHeaders.Accept.Add(
                    new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue(
                        "application/json"));

                HttpResponseMessage response =
                    await client.GetAsync(url);

                string json =
                    await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    return StatusCode(
                        (int)response.StatusCode,
                        json);
                }

                var result =
                    JsonSerializer.Deserialize<CityApiResponse>(
                        json,
                        new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        });

                if (result?.Data == null)
                {
                    return Json(new List<City>());
                }

                var cities = result.Data
                    .OrderBy(x => x.Name)
                    .Select(x => new
                    {
                        id = x.Id,
                        name = x.Name,
                        countryCode = x.CountryCode,
                        stateCode = x.StateCode
                    })
                    .ToList();

                return Json(cities);
            }
            catch (Exception ex)
            {
                return StatusCode(
                    500,
                    "City API Error: " + ex.Message);
            }
        }

        // =========================================================
        // API RESPONSE MODELS
        // =========================================================

        [HttpPost]
        [Route("Organization/TogglePostStatus")]
        public IActionResult TogglePostStatus(int id)
        {
            string? connectionString = _configuration.GetConnectionString("DefaultConnection");

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return Json(new
                {
                    success = false,
                    message = "Database connection string not found."
                });
            }

            using SqlConnection con = new SqlConnection(connectionString);

            string query = @"UPDATE tblPost
            SET nBit = CASE
           WHEN nBit = 1 THEN 0
           ELSE 1
       END,
       dModDate = GETDATE()
   OUTPUT INSERTED.nBit
   WHERE nID = @nID";

            using SqlCommand cmd =
                new SqlCommand(query, con);

            cmd.Parameters.AddWithValue("@nID", id);

            con.Open();

            object? result = cmd.ExecuteScalar();

            if (result == null || result == DBNull.Value)
            {
                return Json(new
                {
                    success = false,
                    message = "Post not found."
                });
            }

            bool newStatus = Convert.ToInt32(result) == 1;

            return Json(new
            {
                success = true,
                enabled = newStatus
            });
        }

        public class CountryApiResponse
        {
            public List<Country> Data { get; set; } = new List<Country>();
        }


        public class StateApiResponse
        {
            public List<State> Data { get; set; } = new List<State>();
        }


        public class CityApiResponse
        {
            public List<City> Data { get; set; } = new List<City>();
        }


        public class Country
        {
            public string Id { get; set; } = string.Empty;

            public string Iso2 { get; set; } = string.Empty;

            public string Name { get; set; } = string.Empty;
        }


        public class State
        {
            public string Id { get; set; } = string.Empty;

            public string Name { get; set; } = string.Empty;

            public string CountryCode { get; set; } = string.Empty;

            public string StateCode { get; set; } = string.Empty;
        }


        public class City
        {
            public string Id { get; set; } = string.Empty;

            public string Name { get; set; } = string.Empty;

            public string CountryCode { get; set; } = string.Empty;

            public string StateCode { get; set; } = string.Empty;
        }


        [HttpGet]
        public IActionResult GetTechnicalSkills()
        {
            var list = new List<OrgPostM>();

            string? connectionString = _configuration.GetConnectionString("DefaultConnection");

            using (SqlConnection con = new SqlConnection(connectionString))
            using (SqlCommand cmd = new SqlCommand("SP_GetTechnicalSkills", con))
            {
                cmd.CommandType = CommandType.StoredProcedure;

                con.Open();

                using (SqlDataReader dr = cmd.ExecuteReader())
                {
                    while (dr.Read())
                    {
                        list.Add(new OrgPostM
                        {
                            nID = Convert.ToInt32(dr["nID"]),

                            nTechnicalSkillID =
                                Convert.ToInt32(dr["nTechnicalSkillID"]),

                            sTechnicalSkillName =
                                dr["sTechnicalSkillName"]?.ToString() ?? "",

                            sTechnicalSkillRating =
                                Convert.ToInt32(dr["sTechnicalSkillRating"]),

                            IsChecked =
                                dr["IsChecked"] != DBNull.Value &&
                                Convert.ToBoolean(dr["IsChecked"])
                        });
                    }
                }
            }

            return Json(list);
        }


        [HttpGet]
        public IActionResult GetMedicalSkills()
        {
            var list = new List<OrgPostM>();

            string? connectionString =
                _configuration.GetConnectionString("DefaultConnection");

            using (SqlConnection con = new SqlConnection(connectionString))
            using (SqlCommand cmd = new SqlCommand("SP_GetMedicalSkills", con))
            {
                cmd.CommandType = CommandType.StoredProcedure;

                con.Open();

                using (SqlDataReader dr = cmd.ExecuteReader())
                {
                    while (dr.Read())
                    {
                        list.Add(new OrgPostM
                        {
                            nID = Convert.ToInt32(dr["nID"]),
                            nMedicalSkillID =
                                Convert.ToInt32(dr["nMedicalSkillID"]),

                            sMedicalSkillName =
                                dr["sMedicalSkillName"]?.ToString() ?? "",

                            sMedicalSkillRating =
                                Convert.ToInt32(dr["sMedicalSkillRating"]),

                            IsChecked =
                                Convert.ToBoolean(dr["IsChecked"])
                        });
                    }
                }
            }

            return Json(list);
        }


        // =========================================================
        // NON-TECHNICAL SKILLS
        // =========================================================

        [HttpGet]
        public IActionResult GetNonTechnicalSkills()
        {
            var list = new List<OrgPostM>();

            string? connectionString =
                _configuration.GetConnectionString("DefaultConnection");

            using (SqlConnection con = new SqlConnection(connectionString))
            using (SqlCommand cmd =
                new SqlCommand("SP_GetNonTechnicalSkills", con))
            {
                cmd.CommandType = CommandType.StoredProcedure;

                con.Open();

                using (SqlDataReader dr = cmd.ExecuteReader())
                {
                    while (dr.Read())
                    {
                        list.Add(new OrgPostM
                        {
                            nID = Convert.ToInt32(dr["nID"]),

                            nNonTechnicalSkillID =
                                Convert.ToInt32(
                                    dr["nNonTechnicalSkillID"]),

                            sNonTechnicalSkillName =
                                dr["sNonTechnicalSkillName"]?.ToString() ?? "",

                            sNonTechnicalSkillRating =
                                Convert.ToInt32(
                                    dr["sNonTechnicalSkillRating"]),

                            IsChecked =
                                Convert.ToBoolean(dr["IsChecked"])
                        });
                    }
                }
            }

            return Json(list);
        }

        [HttpPost]
        public IActionResult AddPost(OrgPostM model)
        {
            try
            {
                string? connectionString =
                    _configuration.GetConnectionString(
                        "DefaultConnection"
                    );

                if (string.IsNullOrWhiteSpace(connectionString))
                {
                    return Json(new
                    {
                        success = false,
                        message =
                            "Database connection string not found."
                    });
                }

                using SqlConnection con =
                    new SqlConnection(connectionString);

                using SqlCommand cmd =
                    new SqlCommand(
                        "SP_AddPost",
                        con
                    );

                cmd.CommandType =
                    CommandType.StoredProcedure;

                // =====================================================
                // ROLE DETAILS
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@nPositionID",
                    model.nPositionID);

                cmd.Parameters.AddWithValue(
                    "@nRequiredTrainees",
                    model.nRequiredTrainees);

                cmd.Parameters.AddWithValue(
                    "@nGenderID",
                    model.nGenderID);

                cmd.Parameters.AddWithValue(
                    "@nMinimumQualificationID",
                    model.nMinimumQualificationID);

                // =====================================================
                // LOCATION
                // =====================================================


                cmd.Parameters.AddWithValue(
                    "@sCountryName",
                    string.IsNullOrWhiteSpace(model.sCountryName)
                        ? DBNull.Value
                        : model.sCountryName);

                cmd.Parameters.AddWithValue(
                    "@sStateName",
                    string.IsNullOrWhiteSpace(model.sStateName)
                        ? DBNull.Value
                        : model.sStateName);

                cmd.Parameters.AddWithValue(
                    "@nCityName",
                    string.IsNullOrWhiteSpace(model.nCityName)
                        ? DBNull.Value
                        : model.nCityName);

                cmd.Parameters.AddWithValue(
                    "@sWorkingHours",
                    model.sWorkingHours ?? (object)DBNull.Value);

                // =====================================================
                // WORK TERMS
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@nInternshipTypeID",
                    model.nInternshipTypeID);

                cmd.Parameters.AddWithValue(
                    "@sWorkingShift",
                    model.sWorkingShift ?? (object)DBNull.Value);

                cmd.Parameters.AddWithValue(
                    "@nInternshipFellowshipTypeID",
                    model.nInternshipFellowshipTypeID);

                cmd.Parameters.AddWithValue(
                    "@sTotalCharges",
                    model.sTotalCharges.HasValue
                        ? model.sTotalCharges.Value
                        : DBNull.Value);

                cmd.Parameters.AddWithValue(
                    "@sCurrency",
                    model.sCurrency ?? (object)DBNull.Value);

                // =====================================================
                // DURATION
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@nTrainingInvolvedID",
                    model.nTrainingInvolvedID);

                cmd.Parameters.AddWithValue(
                    "@nInternshipDurationID",
                    model.nInternshipDurationID);

                cmd.Parameters.AddWithValue(
                    "@dStartDate",
                    model.dStartDate);

                cmd.Parameters.AddWithValue(
                    "@dCompletionDate",
                    model.dCompletionDate);

                // =====================================================
                // MODE
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@nInternshipModeID",
                    model.nInternshipModeID);

                cmd.Parameters.AddWithValue(
                    "@sDivyang",
                    model.sDivyang ?? (object)DBNull.Value);

                cmd.Parameters.AddWithValue(
                    "@sLanguageKnown",
                    model.sLanguageKnown ?? (object)DBNull.Value);

                // =====================================================
                // WORKING DAYS / FACILITIES
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@sWorkingDays",
                    string.IsNullOrWhiteSpace(
                        model.sWorkingDays)
                        ? DBNull.Value
                        : model.sWorkingDays);

                cmd.Parameters.AddWithValue(
                    "@sFacilities",
                    string.IsNullOrWhiteSpace(
                        model.sFacilities)
                        ? DBNull.Value
                        : model.sFacilities);

                // =====================================================
                // SKILLS
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@sMedicalSkills",
                    string.IsNullOrWhiteSpace(
                        model.sMedicalSkills)
                        ? DBNull.Value
                        : model.sMedicalSkills);

                cmd.Parameters.AddWithValue(
                    "@sTechnicalSkills",
                    string.IsNullOrWhiteSpace(
                        model.sTechnicalSkills)
                        ? DBNull.Value
                        : model.sTechnicalSkills);

                cmd.Parameters.AddWithValue(
                    "@sNonTechnicalSkills",
                    string.IsNullOrWhiteSpace(
                        model.sNonTechnicalSkills)
                        ? DBNull.Value
                        : model.sNonTechnicalSkills);

                // =====================================================
                // ORGANIZATION
                // =====================================================

                // TEMPORARY
                // Replace this with logged-in organization ID.
                cmd.Parameters.AddWithValue(
                    "@nOrgID",
                    1);

                // =====================================================
                // EXECUTE
                // =====================================================

                con.Open();

                object? result =
                    cmd.ExecuteScalar();

                int newPostID =
                    result != null &&
                    result != DBNull.Value
                        ? Convert.ToInt32(result)
                        : 0;

                return Json(new
                {
                    success = true,
                    message =
                        "Post added successfully.",
                    nID = newPostID
                });
            }
            catch (Exception ex)
            {
                return Json(new
                {
                    success = false,
                    message = ex.Message
                });
            }
        }
        [HttpGet]
        [Route("Organization/PostDetails/{id}")]
        public IActionResult PostDetails(string? id)
        {
            int? orgId = HttpContext.Session.GetInt32("OrgID");

            if (orgId == null)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }
            //int? sessionOrgID = HttpContext.Session.GetInt32("OrgID");

            //if (sessionOrgID == null)
            //{
            //    return RedirectToAction("OrganizationLogin", "Account");
            //}
            //int orgID = sessionOrgID.Value;
            var organization = _repository.GetOrganizationRegistrationDetails(orgId.Value);

            if (organization == null)
            {
                return NotFound("Organization registration not found.");
            }

            // =====================================================
            // CHECK REGISTRATION DATE
            // =====================================================

            if (organization.Value.RegDate == null)
            {
                return BadRequest("Organization Registration Date is missing.");
            }

            // =====================================================
            // CREATE ORGANIZATION CODE
            //
            // Example:
            // RegDate = 26/07/2026
            // nID     = 1
            //
            // Result = OR26072601
            // =====================================================

            string organizationCode = "OR" + organization.Value.RegDate.Value.ToString("ddMMyy") + organization.Value.OrganizationID.ToString("D2");

            // =====================================================
            // IF ID IS NOT PRESENT
            // REDIRECT TO CODE URL
            // =====================================================

            //if (string.IsNullOrEmpty(id))
            //{
            //    return RedirectToAction("Dashboard", "Organization", new { id = organizationCode });
            //}

            // =====================================================
            // CHECK ORGANIZATION CODE
            // =====================================================

            if (!string.Equals(id, organizationCode, StringComparison.OrdinalIgnoreCase))
            {
                return NotFound();
            }

            ViewBag.OrgCode = organizationCode;

            List<OrgPostM> posts = new List<OrgPostM>();
            using (SqlConnection con = new SqlConnection(_configuration.GetConnectionString("DefaultConnection")))
            {
                using (SqlCommand cmd = new SqlCommand("SP_GetOrgPostsWithMatchingTraineeCount", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@nOrgID", orgId);
                    con.Open();
                    using (SqlDataReader dr = cmd.ExecuteReader())
                    {
                        while (dr.Read())
                        {
                            OrgPostM item = new OrgPostM();
                            item.nID = Convert.ToInt32(dr["nID"]);
                            item.nPositionID = Convert.ToInt32(dr["nPositionID"]);
                            item.sPositionName = dr["sPositionName"]?.ToString() ?? "";
                            item.nRequiredTrainees = Convert.ToInt32(dr["nRequiredTrainees"]);
                            item.MatchingTraineeCount = Convert.ToInt32(dr["MatchingTraineeCount"]);
                            item.nGenderID = Convert.ToInt32(dr["nGenderID"]);
                            item.sGenderName = dr["sGenderName"]?.ToString() ?? "";
                            item.nMinimumQualificationID = Convert.ToInt32(dr["nMinimumQualificationID"]);
                            item.sMinimumQualificationName = dr["sMinimumQualificationName"]?.ToString() ?? "";
                            item.sCountryName = dr["sCountryName"]?.ToString() ?? "";
                            item.sStateName = dr["sStateName"]?.ToString() ?? "";
                            item.nCityName = dr["nCityName"]?.ToString() ?? "";
                            item.sWorkingHours = dr["sWorkingHours"]?.ToString() ?? "";
                            item.nInternshipTypeID = Convert.ToInt32(dr["nInternshipTypeID"]);
                            item.sInternshipTypeName = dr["sInternshipTypeName"]?.ToString() ?? "";
                            item.sWorkingShift = dr["sWorkingShift"]?.ToString() ?? "";
                            item.nInternshipFellowshipTypeID = Convert.ToInt32(dr["nInternshipFellowshipTypeID"]);
                            item.sInternshipFellowshipTypeName = dr["sInternshipFellowshipTypeName"]?.ToString() ?? "";
                            item.nTrainingInvolvedID = Convert.ToInt32(dr["nTrainingInvolvedID"]);
                            item.sTrainingInvolvedName = dr["sTrainingInvolvedName"]?.ToString() ?? "";
                            item.nInternshipDurationID = Convert.ToInt32(dr["nInternshipDurationID"]);
                            item.sInternshipDurationName = dr["sInternshipDurationName"]?.ToString() ?? "";
                            item.nInternshipModeID = Convert.ToInt32(dr["nInternshipModeID"]);
                            item.sInternshipModeName = dr["sInternshipModeName"]?.ToString() ?? "";
                            item.sDivyang = dr["sDivyang"]?.ToString() ?? "";
                            item.sWorkingDays = dr["sWorkingDays"]?.ToString() ?? "";
                            item.sFacilities = dr["sFacilities"]?.ToString() ?? "";
                            item.dRegisterDate = dr["dRegisterDate"] == DBNull.Value ? null : Convert.ToDateTime(dr["dRegisterDate"]);
                            item.dModDate = dr["dModDate"] == DBNull.Value ? null : Convert.ToDateTime(dr["dModDate"]);
                            item.nBit = dr["nBit"] != DBNull.Value && Convert.ToBoolean(dr["nBit"]);
                            item.nSABit = dr["nSABit"] != DBNull.Value && Convert.ToBoolean(dr["nSABit"]);
                            item.nOrgID = Convert.ToInt32(dr["nOrgID"]);
                            posts.Add(item);
                        }
                    }
                }
            }
            ViewBag.OrgCode = id;
            return View(posts);
        }

        [HttpPost]
        [Route("Organization/DisablePost/{id}")]
        public IActionResult DisablePost(int id)
        {
            int? orgID = HttpContext.Session.GetInt32("OrgID");


            if (orgID == null)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }

            using (SqlConnection con = new SqlConnection(
                _configuration.GetConnectionString("DefaultConnection")))
            {
                using (SqlCommand cmd = new SqlCommand(
                    @"UPDATE tblPost
          SET nBit = 0,
              dModDate = GETDATE()
          WHERE nID = @nID
            AND nOrgID = @nOrgID", con))
                {
                    cmd.Parameters.AddWithValue("@nID", id);
                    cmd.Parameters.AddWithValue("@nOrgID", orgID.Value);

                    con.Open();
                    cmd.ExecuteNonQuery();
                }
            }

            ViewBag.OrgCode = id;
            return RedirectToAction("PostDetails");
        }


        [HttpPost]
        public IActionResult EnablePost(int id)
        {
            int? orgID = HttpContext.Session.GetInt32("OrgID");

            if (orgID == null)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }

            using (SqlConnection con = new SqlConnection(
                _configuration.GetConnectionString("DefaultConnection")))
            {
                using (SqlCommand cmd = new SqlCommand(
                    @"UPDATE tblPost
          SET nBit = 1,
              dModDate = GETDATE()
          WHERE nID = @nID
            AND nOrgID = @nOrgID", con))
                {
                    cmd.Parameters.AddWithValue("@nID", id);
                    cmd.Parameters.AddWithValue("@nOrgID", orgID.Value);

                    con.Open();
                    cmd.ExecuteNonQuery();
                }
            }

            return RedirectToAction("PostDetails");
        }

        // =========================================================
        // EDIT POST - GET
        // =========================================================

        [HttpGet]
        public IActionResult EditPost(int id)
        {
            int? sessionOrgID = HttpContext.Session.GetInt32("OrgID");

            if (sessionOrgID == null)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }

            int orgID = sessionOrgID.Value;

            OrgPostM model = new OrgPostM();

            string connectionString =
                _configuration.GetConnectionString("DefaultConnection")!;

            using (SqlConnection con = new SqlConnection(connectionString))
            using (SqlCommand cmd = new SqlCommand(@"
SELECT
    nID,
    nOrgID,
    nPositionID,
    nRequiredTrainees,
    nGenderID,
    nMinimumQualificationID,
       sCountryName,
        sStateName,
        nCityName,
    sWorkingHours,
    nInternshipTypeID,
    sWorkingShift,
    nInternshipFellowshipTypeID,
    sTotalCharges,
    sCurrency,
    nTrainingInvolvedID,
    nInternshipDurationID,
    dStartDate,
    dCompletionDate,
    nInternshipModeID,
    sDivyang,
    sLanguageKnown,
    sWorkingDays,
    sFacilities,
    sMedicalSkills,
    sTechnicalSkills,
    sNonTechnicalSkills
FROM tblPost
WHERE nID = @nID
  AND nOrgID = @nOrgID", con))
            {
                cmd.Parameters.Add("@nID", SqlDbType.Int).Value = id;
                cmd.Parameters.Add("@nOrgID", SqlDbType.Int).Value = orgID;

                con.Open();

                using (SqlDataReader dr = cmd.ExecuteReader())
                {
                    if (!dr.Read())
                    {
                        return NotFound("Post not found.");
                    }

                    model.nID =
                        Convert.ToInt32(dr["nID"]);

                    model.nOrgID =
                        Convert.ToInt32(dr["nOrgID"]);

                    model.nPositionID =
                        Convert.ToInt32(dr["nPositionID"]);

                    model.nRequiredTrainees =
                        Convert.ToInt32(dr["nRequiredTrainees"]);

                    model.nGenderID =
                        Convert.ToInt32(dr["nGenderID"]);

                    model.nMinimumQualificationID =
                        Convert.ToInt32(dr["nMinimumQualificationID"]);

                    model.sCountryName =
               dr["sCountryName"] == DBNull.Value
                   ? ""
                   : dr["sCountryName"].ToString()!;

                    model.sStateName =
                        dr["sStateName"] == DBNull.Value
                            ? ""
                            : dr["sStateName"].ToString()!;

                    model.nCityName =
                        dr["nCityName"] == DBNull.Value
                            ? ""
                            : dr["nCityName"].ToString()!;

                    model.sWorkingHours =
                        dr["sWorkingHours"] == DBNull.Value
                            ? ""
                            : dr["sWorkingHours"].ToString()!;

                    model.nInternshipTypeID =
                        Convert.ToInt32(dr["nInternshipTypeID"]);

                    model.sWorkingShift =
                        dr["sWorkingShift"] == DBNull.Value
                            ? ""
                            : dr["sWorkingShift"].ToString()!;

                    model.nInternshipFellowshipTypeID =
                        Convert.ToInt32(dr["nInternshipFellowshipTypeID"]);

                    if (dr["sTotalCharges"] != DBNull.Value)
                    {
                        model.sTotalCharges =
                            Convert.ToDecimal(dr["sTotalCharges"]);
                    }

                    model.sCurrency =
                        dr["sCurrency"] == DBNull.Value
                            ? ""
                            : dr["sCurrency"].ToString()!;

                    model.nTrainingInvolvedID =
                        Convert.ToInt32(dr["nTrainingInvolvedID"]);

                    model.nInternshipDurationID =
                        Convert.ToInt32(dr["nInternshipDurationID"]);

                    model.dStartDate =
                        Convert.ToDateTime(dr["dStartDate"]);

                    model.dCompletionDate =
                        Convert.ToDateTime(dr["dCompletionDate"]);

                    model.nInternshipModeID =
                        Convert.ToInt32(dr["nInternshipModeID"]);

                    model.sDivyang =
                        dr["sDivyang"] == DBNull.Value
                            ? ""
                            : dr["sDivyang"].ToString()!;

                    model.sLanguageKnown =
                        dr["sLanguageKnown"] == DBNull.Value
                            ? ""
                            : dr["sLanguageKnown"].ToString()!;

                    model.sWorkingDays =
                        dr["sWorkingDays"] == DBNull.Value
                            ? ""
                            : dr["sWorkingDays"].ToString()!;

                    model.sFacilities =
                        dr["sFacilities"] == DBNull.Value
                            ? ""
                            : dr["sFacilities"].ToString()!;

                    model.sMedicalSkills =
                        dr["sMedicalSkills"] == DBNull.Value
                            ? ""
                            : dr["sMedicalSkills"].ToString()!;

                    model.sTechnicalSkills =
                        dr["sTechnicalSkills"] == DBNull.Value
                            ? ""
                            : dr["sTechnicalSkills"].ToString()!;

                    model.sNonTechnicalSkills =
                        dr["sNonTechnicalSkills"] == DBNull.Value
                            ? ""
                            : dr["sNonTechnicalSkills"].ToString()!;
                }
            }

            // Convert comma-separated values into checkbox lists
            if (!string.IsNullOrWhiteSpace(model.sWorkingDays))
            {
                model.WorkingDays =
                    model.sWorkingDays
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => x.Trim())
                        .ToList();
            }

            if (!string.IsNullOrWhiteSpace(model.sFacilities))
            {
                model.Facilities =
                    model.sFacilities
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => x.Trim())
                        .ToList();
            }

            if (!string.IsNullOrWhiteSpace(model.sTechnicalSkills))
            {
                model.TechnicalSkillIDs =
                    model.sTechnicalSkills
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => int.Parse(x.Trim()))
                        .ToList();
            }

            if (!string.IsNullOrWhiteSpace(model.sMedicalSkills))
            {
                model.MedicalSkillIDs =
                    model.sMedicalSkills
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => int.Parse(x.Trim()))
                        .ToList();
            }

            if (!string.IsNullOrWhiteSpace(model.sNonTechnicalSkills))
            {
                model.NonTechnicalSkillIDs =
                    model.sNonTechnicalSkills
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => int.Parse(x.Trim()))
                        .ToList();
            }

            return View(model);
        }

        // =========================================================
        // EDIT POST - POST
        // =========================================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult EditPost(OrgPostM model)
        {
            int? sessionOrgID = HttpContext.Session.GetInt32("OrgID");
            if (sessionOrgID == null)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }

            int orgID = sessionOrgID.Value;
            model.nOrgID = orgID;
            try
            {
                string connectionString = _configuration.GetConnectionString("DefaultConnection")!;

                using (SqlConnection con = new SqlConnection(connectionString))
                using (SqlCommand cmd = new SqlCommand("SP_UpdateOrganizationPost", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;

                    // =====================================================
                    // ID
                    // =====================================================

                    cmd.Parameters.AddWithValue("@nID", model.nID);
                    cmd.Parameters.AddWithValue("@nOrgID", orgID);

                    // =====================================================
                    // ROLE DETAILS
                    // =====================================================

                    cmd.Parameters.AddWithValue("@nPositionID", model.nPositionID);
                    cmd.Parameters.AddWithValue("@nRequiredTrainees", model.nRequiredTrainees);
                    cmd.Parameters.AddWithValue("@nGenderID", model.nGenderID);
                    cmd.Parameters.AddWithValue("@nMinimumQualificationID", model.nMinimumQualificationID);

                    // =====================================================
                    // LOCATION
                    // =====================================================

                    cmd.Parameters.AddWithValue("@sCountryName", string.IsNullOrWhiteSpace(model.sCountryName) ? DBNull.Value : model.sCountryName);
                    cmd.Parameters.AddWithValue("@sStateName", string.IsNullOrWhiteSpace(model.sStateName) ? DBNull.Value : model.sStateName);
                    cmd.Parameters.AddWithValue("@nCityName", string.IsNullOrWhiteSpace(model.nCityName) ? DBNull.Value : model.nCityName);
                    cmd.Parameters.AddWithValue("@sWorkingHours", model.sWorkingHours ?? (object)DBNull.Value);

                    // =====================================================
                    // WORK TERMS
                    // =====================================================

                    cmd.Parameters.AddWithValue("@nInternshipTypeID", model.nInternshipTypeID);
                    cmd.Parameters.AddWithValue("@sWorkingShift", model.sWorkingShift ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@nInternshipFellowshipTypeID", model.nInternshipFellowshipTypeID);
                    cmd.Parameters.AddWithValue("@sTotalCharges", model.sTotalCharges.HasValue ? model.sTotalCharges.Value : DBNull.Value);
                    cmd.Parameters.AddWithValue("@sCurrency", string.IsNullOrWhiteSpace(model.sCurrency) ? "NA" : model.sCurrency);

                    // =====================================================
                    // DURATION
                    // =====================================================

                    cmd.Parameters.AddWithValue("@nTrainingInvolvedID", model.nTrainingInvolvedID);
                    cmd.Parameters.AddWithValue("@nInternshipDurationID", model.nInternshipDurationID);
                    cmd.Parameters.AddWithValue("@dStartDate", model.dStartDate);
                    cmd.Parameters.AddWithValue("@dCompletionDate", model.dCompletionDate);

                    // =====================================================
                    // MODE
                    // =====================================================

                    cmd.Parameters.AddWithValue("@nInternshipModeID", model.nInternshipModeID);
                    cmd.Parameters.AddWithValue("@sDivyang", model.sDivyang ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@sLanguageKnown", model.sLanguageKnown ?? (object)DBNull.Value);

                    // =====================================================
                    // WORKING DAYS
                    // =====================================================

                    string workingDays = model.WorkingDays != null && model.WorkingDays.Count > 0 ? string.Join(",", model.WorkingDays) : model.sWorkingDays ?? "";
                    cmd.Parameters.AddWithValue("@sWorkingDays", string.IsNullOrWhiteSpace(workingDays) ? DBNull.Value : workingDays);

                    // =====================================================
                    // FACILITIES
                    // =====================================================

                    string facilities = model.Facilities != null && model.Facilities.Count > 0 ? string.Join(",", model.Facilities) : model.sFacilities ?? "";
                    cmd.Parameters.AddWithValue("@sFacilities", string.IsNullOrWhiteSpace(facilities) ? DBNull.Value : facilities);

                    // =====================================================
                    // SKILLS
                    // =====================================================

                    string technicalSkills = model.TechnicalSkillIDs != null && model.TechnicalSkillIDs.Count > 0
                            ? string.Join(",", model.TechnicalSkillIDs) : model.sTechnicalSkills ?? "";

                    string medicalSkills = model.MedicalSkillIDs != null && model.MedicalSkillIDs.Count > 0
                            ? string.Join(",", model.MedicalSkillIDs) : model.sMedicalSkills ?? "";

                    string nonTechnicalSkills = model.NonTechnicalSkillIDs != null && model.NonTechnicalSkillIDs.Count > 0 ? string.Join(",", model.NonTechnicalSkillIDs) : model.sNonTechnicalSkills ?? "";

                    cmd.Parameters.AddWithValue("@sMedicalSkills", string.IsNullOrWhiteSpace(medicalSkills) ? DBNull.Value : medicalSkills);
                    cmd.Parameters.AddWithValue("@sTechnicalSkills", string.IsNullOrWhiteSpace(technicalSkills) ? DBNull.Value : technicalSkills);
                    cmd.Parameters.AddWithValue("@sNonTechnicalSkills", string.IsNullOrWhiteSpace(nonTechnicalSkills) ? DBNull.Value : nonTechnicalSkills);

                    // =====================================================
                    // UPDATE
                    // =====================================================

                    con.Open();
                    int rows = cmd.ExecuteNonQuery();

                    if (rows <= 0)
                    {
                        TempData["Error"] = "Post was not updated.";
                        return View(model);
                    }
                }
                TempData["Success"] = "Post updated successfully.";
                return RedirectToAction("PostDetails", new { id = orgID });
            }
            catch (Exception ex)
            {
                TempData["Error"] = ex.Message;
                return View(model);
            }
        }

        //radhika25-09

        [HttpGet]
        public IActionResult SelectedTrainees()
        {
            return View();
        }

        [HttpGet]
        public IActionResult Charts()
        {
            return View();
        }


        ///anam  OrgTopSearch
        [HttpGet]
        public IActionResult OrgTopSearch()
        {
            List<TraineeProfileListM> trainees = new List<TraineeProfileListM>();

            string connectionString = _configuration.GetConnectionString("DefaultConnection");

            using (SqlConnection con = new SqlConnection(connectionString))
            using (SqlCommand cmd = new SqlCommand("SP_GetOrganizationTraineeProfiles", con))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                con.Open();

                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        trainees.Add(new TraineeProfileListM
                        {
                            SrNo = reader["SrNo"] == DBNull.Value ? 0 : Convert.ToInt32(reader["SrNo"]),
                            CandidateID = reader["CandidateID"] == DBNull.Value ? 0 : Convert.ToInt32(reader["CandidateID"]),
                            CandidateName = reader["CandidateName"]?.ToString() ?? "",
                            Photo = reader["Photo"]?.ToString() ?? "",
                            TechnicalSkill = reader["TechnicalSkill"]?.ToString() ?? "",
                            NonTechnicalSkill = reader["NonTechnicalSkill"]?.ToString() ?? "",
                            MedicalSkill = reader["MedicalSkill"]?.ToString() ?? "",
                            Country = reader["Country"]?.ToString() ?? "",
                            State = reader["State"]?.ToString() ?? "",
                            City = reader["City"]?.ToString() ?? ""
                        });
                    }
                }
            }



            //anam start statics
            var model = new OrganizationStatisticsVM();

            // TOP CITIES
            model.TopCities = trainees
                .Where(x => !string.IsNullOrWhiteSpace(x.City))
                .GroupBy(x => x.City.Trim())
                .Select(g => new ChartItemVM
                {
                    Name = g.Key,
                    Count = g.Count(),
                    Percentage = trainees.Count == 0
                        ? 0
                        : Math.Round((double)g.Count() / trainees.Count * 100, 2)
                })
                .OrderByDescending(x => x.Count)
                .Take(3)
                .ToList();

            // TOP SKILLS
            var allSkills = trainees
                .SelectMany(x => new[]
                {
        x.TechnicalSkill,
        x.NonTechnicalSkill,
        x.MedicalSkill
                })
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .SelectMany(x => x.Split(',', StringSplitOptions.RemoveEmptyEntries))
                .Select(x => x.Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList();

            model.TopSkills = allSkills
                .GroupBy(x => x, StringComparer.OrdinalIgnoreCase)
                .Select(g => new ChartItemVM
                {
                    Name = g.Key,
                    Count = g.Count(),
                    Percentage = allSkills.Count == 0
                        ? 0
                        : Math.Round((double)g.Count() / allSkills.Count * 100, 2)
                })
                .OrderByDescending(x => x.Count)
                .Take(3)
                .ToList();

            // TOP FIELDS
            var fieldCounts = new List<ChartItemVM>
{
    new ChartItemVM
    {
        Name = "Technical Skill",
        Count = trainees.Count(x => !string.IsNullOrWhiteSpace(x.TechnicalSkill))
    },
    new ChartItemVM
    {
        Name = "Non-Technical Skill",
        Count = trainees.Count(x => !string.IsNullOrWhiteSpace(x.NonTechnicalSkill))
    },
    new ChartItemVM
    {
        Name = "Medical Skill",
        Count = trainees.Count(x => !string.IsNullOrWhiteSpace(x.MedicalSkill))
    }
};

            int totalFields = fieldCounts.Sum(x => x.Count);

            model.TopFields = fieldCounts
                .Select(x => new ChartItemVM
                {
                    Name = x.Name,
                    Count = x.Count,
                    Percentage = totalFields == 0
                        ? 0
                        : Math.Round((double)x.Count / totalFields * 100, 2)
                })
                .ToList();

            return View(model);
            ///anam end statics
        }



        [HttpGet]
        [Route("Organization/AppliedTrainees/{id}")]
        public IActionResult AppliedTrainees(string? id)
        {
            int? sessionOrgID = HttpContext.Session.GetInt32("OrgID");

            if (sessionOrgID == null)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }

            int orgID = sessionOrgID.Value;

            List<OrgPostM> posts = new List<OrgPostM>();

            // Total Applied Trainees Count
            int totalAppliedTrainees = 0;

            string connectionString =
                _configuration.GetConnectionString("DefaultConnection");

            using (SqlConnection con = new SqlConnection(connectionString))
            {
                using (SqlCommand cmd = new SqlCommand(
                    "SP_BrowseTRApplyForAllPost", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;

                    cmd.Parameters.Add("@OrganizationID", SqlDbType.Int)
                                  .Value = orgID;

                    con.Open();

                    using (SqlDataReader dr = cmd.ExecuteReader())
                    {
                        while (dr.Read())
                        {
                            OrgPostM item = new OrgPostM();

                            // Post ID
                            item.nID = dr["PostId"] == DBNull.Value
                                ? 0
                                : Convert.ToInt32(dr["PostId"]);

                            // Position Name
                            item.sPositionName =
                                dr["PositionName"] == DBNull.Value
                                    ? ""
                                    : dr["PositionName"].ToString();

                            // Position ID
                            item.nPositionID = dr["PositionId"] == DBNull.Value
                                ? 0
                                : Convert.ToInt32(dr["PositionId"]);

                            // Number of applied trainees
                            item.MatchingTraineeCount =
                                dr["CandidateCount"] == DBNull.Value
                                    ? 0
                                    : Convert.ToInt32(dr["CandidateCount"]);

                            // ADD TOTAL APPLIED TRAINEES
                            totalAppliedTrainees += item.MatchingTraineeCount;

                            // Actual post creation/start date
                            if (dr["PostCreationDate"] != DBNull.Value)
                            {
                                item.dStartDate =
                                    Convert.ToDateTime(dr["PostCreationDate"]);
                            }
                            else
                            {
                                item.dStartDate = DateTime.MinValue;
                            }

                            // Organization ID
                            item.nOrgID = orgID;

                            posts.Add(item);
                        }
                    }
                }
            }

            // =====================================================
            // TOTAL APPLIED TRAINEES
            // =====================================================

            ViewBag.TraineesApplied = totalAppliedTrainees;

            // Organization Code
            ViewBag.OrgCode = id;

            return View(posts);
        }
        //[HttpGet]
        //[Route("Organization/AppliedTrainees/{id}")]
        //public IActionResult AppliedTrainees(string id)
        //{
        //    int? sessionOrgID = HttpContext.Session.GetInt32("OrgID");

        //    if (sessionOrgID == null)
        //    {
        //        return RedirectToAction("OrganizationLogin", "Account");
        //    }

        //    int orgID = sessionOrgID.Value;

        //    List<OrgPostM> posts = new List<OrgPostM>();

        //    string connectionString =
        //        _configuration.GetConnectionString("DefaultConnection");

        //    using (SqlConnection con = new SqlConnection(connectionString))
        //    {
        //        using (SqlCommand cmd = new SqlCommand(
        //            "SP_BrowseTRApplyForAllPost", con))
        //        {
        //            cmd.CommandType = CommandType.StoredProcedure;

        //            cmd.Parameters.Add("@OrganizationID", SqlDbType.Int)
        //                          .Value = orgID;

        //            con.Open();

        //            using (SqlDataReader dr = cmd.ExecuteReader())
        //            {
        //                while (dr.Read())
        //                {
        //                    OrgPostM item = new OrgPostM();

        //                    // Post ID
        //                    item.nID = dr["PostId"] == DBNull.Value
        //                        ? 0
        //                        : Convert.ToInt32(dr["PostId"]);

        //                    // Position Name
        //                    item.sPositionName = dr["PositionName"] == DBNull.Value ? "" : dr["PositionName"].ToString();

        //                    // Position ID
        //                    item.nPositionID = dr["PositionId"] == DBNull.Value
        //                        ? 0
        //                        : Convert.ToInt32(dr["PositionId"]);

        //                    // Number of applied/final selected trainees
        //                    item.MatchingTraineeCount =
        //                        dr["CandidateCount"] == DBNull.Value
        //                            ? 0
        //                            : Convert.ToInt32(dr["CandidateCount"]);

        //                    // Actual post creation/start date
        //                    if (dr["PostCreationDate"] != DBNull.Value)
        //                    {
        //                        item.dStartDate = Convert.ToDateTime(dr["PostCreationDate"]);
        //                    }
        //                    else
        //                    {
        //                        item.dStartDate = DateTime.MinValue;
        //                    }

        //                    // Organization ID
        //                    item.nOrgID = orgID;

        //                    posts.Add(item);
        //                }
        //            }
        //        }
        //    }

        //    ViewBag.OrgCode = id;

        //    return View(posts);
        //}

        //khushi -- 29-09-2026

        [HttpGet]
        public IActionResult OrgCharts()
        {
            int? orgId =
                HttpContext.Session.GetInt32("OrgID");

            if (orgId == null || orgId <= 0)
            {
                return RedirectToAction(
                    "OrganizationLogin",
                    "Account");
            }

            string organizationName =
                HttpContext.Session.GetString("OrgName")
                ?? "";

            // =====================================================
            // 1. ELIGIBLE TRAINEE CHART
            //    USING OrgPostM.MatchingTraineeCount
            // =====================================================

            List<OrgPostM> posts =
                new List<OrgPostM>();

            using (SqlConnection con =
                new SqlConnection(
                    _configuration.GetConnectionString("DefaultConnection")))
            {
                using (SqlCommand cmd =
                    new SqlCommand(
                        "SP_GetOrgPostsWithMatchingTraineeCount",
                        con))
                {
                    cmd.CommandType =
                        CommandType.StoredProcedure;

                    cmd.Parameters.AddWithValue(
                        "@nOrgID",
                        orgId.Value);

                    con.Open();

                    using (SqlDataReader dr =
                        cmd.ExecuteReader())
                    {
                        while (dr.Read())
                        {
                            OrgPostM item =
                                new OrgPostM();

                            item.nID =
                                dr["nID"] == DBNull.Value
                                ? 0
                                : Convert.ToInt32(
                                    dr["nID"]);

                            item.MatchingTraineeCount =
                                dr["MatchingTraineeCount"] == DBNull.Value
                                ? 0
                                : Convert.ToInt32(
                                    dr["MatchingTraineeCount"]);

                            item.dRegisterDate =
                                dr["dRegisterDate"] == DBNull.Value
                                ? null
                                : Convert.ToDateTime(
                                    dr["dRegisterDate"]);

                            item.nOrgID =
                                dr["nOrgID"] == DBNull.Value
                                ? orgId.Value
                                : Convert.ToInt32(
                                    dr["nOrgID"]);

                            posts.Add(item);
                        }
                    }
                }
            }


            // =====================================================
            // CONVERT OrgPostM DATA TO CHART DATA
            // =====================================================

            List<OrganizationChartViewModel> areaChartData =
                posts
                    .Where(x =>
                        x.dRegisterDate.HasValue)
                    .GroupBy(x => new
                    {
                        Year =
                            x.dRegisterDate.Value.Year,

                        Month =
                            x.dRegisterDate.Value.Month
                    })
                    .Select(g =>
                        new OrganizationChartViewModel
                        {
                            PostYear =
                                g.Key.Year,

                            PostMonth =
                                g.Key.Month,

                            TotalEligibleTrainees =
                                g.Sum(x =>
                                    x.MatchingTraineeCount)
                        })
                    .OrderBy(x => x.PostYear)
                    .ThenBy(x => x.PostMonth)
                    .ToList();


            // =====================================================
            // 2. CANDIDATE REGISTRATION CHART
            // =====================================================

            List<OrganizationChartViewModel> barChartData =
                GetBarChartData();


            // =====================================================
            // ORGANIZATION NAME
            // =====================================================

            ViewBag.OrganizationName =
                organizationName;


            // =====================================================
            // VIEW MODEL
            // =====================================================

            var viewModel =
                new OrganizationChartsViewModel
                {
                    AreaChartData =
                        areaChartData,

                    BarChartData =
                        barChartData
                };


            return View(viewModel);
        }

        //khushi -- 29-09-2026
        // =========================================================
        // AREA CHART DATA
        // =========================================================

        private List<OrganizationChartViewModel> GetAreaChartData(int organizationId)
        {
            var areaChartDataList =
                new List<OrganizationChartViewModel>();

            string connectionString =
                _configuration.GetConnectionString(
                    "DefaultConnection")
                ?? throw new InvalidOperationException(
                    "DefaultConnection was not found.");

            using (SqlConnection connection =
                   new SqlConnection(connectionString))
            {
                using (SqlCommand command =
                       new SqlCommand(
                           "SP_BrowseOrgAreaChart",
                           connection))
                {
                    command.CommandType =
                        CommandType.StoredProcedure;

                    command.Parameters.Add(
                        "@OrganizationID",
                        SqlDbType.Int).Value =
                        organizationId;

                    connection.Open();

                    using (SqlDataReader reader =
                           command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            areaChartDataList.Add(
                                new OrganizationChartViewModel
                                {
                                    PostYear = reader["PostYear"] != DBNull.Value
                                            ? Convert.ToInt32(
                                                reader["PostYear"])
                                            : 0,

                                    PostMonth =
                                        reader["PostMonth"] != DBNull.Value
                                            ? Convert.ToInt32(
                                                reader["PostMonth"])
                                            : 0,

                                    TotalEligibleTrainees =
                                        reader["TotalEligibleTrainees"]
                                        != DBNull.Value
                                            ? Convert.ToInt32(
                                                reader[
                                                    "TotalEligibleTrainees"])
                                            : 0
                                });
                        }
                    }
                }
            }

            return areaChartDataList;
        }

        //khushi -- 29-09-2026
        // =========================================================
        // CANDIDATE MONTHLY REGISTRATION CHART
        // tblcandidateRegister
        // =========================================================

        private List<OrganizationChartViewModel> GetBarChartData()
        {
            var candidateChartData =
                new List<OrganizationChartViewModel>();

            string connectionString =
                _configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException(
                    "DefaultConnection was not found.");

            using (SqlConnection connection =
                   new SqlConnection(connectionString))
            {
                using (SqlCommand command =
                       new SqlCommand(
                           "SP_BrowseCandidateMonthlyRegistration",
                           connection))
                {
                    command.CommandType =
                        CommandType.StoredProcedure;

                    connection.Open();

                    using (SqlDataReader reader =
                           command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            candidateChartData.Add(
                                new OrganizationChartViewModel
                                {
                                    RegistrationYear =
                                        reader["RegistrationYear"] != DBNull.Value
                                            ? Convert.ToInt32(
                                                reader["RegistrationYear"])
                                            : 0,

                                    RegistrationMonth =
                                        reader["RegistrationMonth"] != DBNull.Value
                                            ? Convert.ToInt32(
                                                reader["RegistrationMonth"])
                                            : 0,

                                    TotalRegistrations =
                                        reader["TotalRegistrations"] != DBNull.Value
                                            ? Convert.ToInt32(
                                                reader["TotalRegistrations"])
                                            : 0
                                });
                        }
                    }
                }
            }

            return candidateChartData;
        }

        #region "Elebible Trianee"
        [HttpGet]
        [Route("Organization/EligibleTrainees/{id:int}")]
        public IActionResult EligibleTrainees(int id, string? orgCode)
        {
            // =====================================================
            // GET ORGANIZATION ID FROM SESSION
            // =====================================================

            int? sessionOrgID = HttpContext.Session.GetInt32("OrgID");

            if (sessionOrgID == null)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }

            int orgID = sessionOrgID.Value;

            List<EligibleTraineeM> trainees = new List<EligibleTraineeM>();

            using (SqlConnection con = new SqlConnection(_configuration.GetConnectionString("DefaultConnection")))
            {
                using (SqlCommand cmd = new SqlCommand("SP_GetCandidatesByPost", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    // Post ID
                    cmd.Parameters.Add("@nID", SqlDbType.Int).Value = id;
                    // Organization ID from SESSION
                    cmd.Parameters.Add("@OrganizationID", SqlDbType.Int).Value = orgID;
                    con.Open();
                    using (SqlDataReader dr = cmd.ExecuteReader())
                    {
                        while (dr.Read())
                        {
                            EligibleTraineeM item = new EligibleTraineeM();
                            item.CandidateID = Convert.ToInt32(dr["CandidateID"]);

                            item.Name =
                                dr["Name"] == DBNull.Value
                                    ? ""
                                    : dr["Name"].ToString();

                            item.EmailID =
                                dr["EmailID"] == DBNull.Value
                                    ? ""
                                    : dr["EmailID"].ToString();

                            item.Gender = dr["Gender"] == DBNull.Value ? null : Convert.ToInt32(dr["Gender"]);
                            item.DateOfBirth = dr["DateOfBirth"] == DBNull.Value ? null : Convert.ToDateTime(dr["DateOfBirth"]);
                            item.PostID = Convert.ToInt32(dr["PostID"]);
                            item.GenderRequired = dr["GenderRequired"] == DBNull.Value
                                    ? null
                                    : Convert.ToInt32(dr["GenderRequired"]);

                            item.InternshipType =
                                dr["InternshipType"] == DBNull.Value
                                    ? null
                                    : Convert.ToInt32(dr["InternshipType"]);

                            item.MinQualification =
                                dr["MinQualification"] == DBNull.Value
                                    ? null
                                    : Convert.ToInt32(dr["MinQualification"]);

                            item.MaxQualification =
                                dr["MaxQualification"] == DBNull.Value
                                    ? null
                                    : Convert.ToInt32(dr["MaxQualification"]);

                            item.MedicalSkill =
                                dr["MedicalSkill"] == DBNull.Value
                                    ? ""
                                    : dr["MedicalSkill"].ToString();

                            item.TechnicalSkill =
                                dr["TechnicalSkill"] == DBNull.Value
                                    ? ""
                                    : dr["TechnicalSkill"].ToString();

                            item.NonTechnicalSkill =
                                dr["NonTechnicalSkill"] == DBNull.Value
                                    ? ""
                                    : dr["NonTechnicalSkill"].ToString();

                            item.MedicalSkillNames =
                                dr["MedicalSkillNames"] == DBNull.Value
                                    ? ""
                                    : dr["MedicalSkillNames"].ToString();

                            item.TechnicalSkillNames =
                                dr["TechnicalSkillNames"] == DBNull.Value
                                    ? ""
                                    : dr["TechnicalSkillNames"].ToString();

                            item.NonTechnicalSkillNames =
                                dr["NonTechnicalSkillNames"] == DBNull.Value
                                    ? ""
                                    : dr["NonTechnicalSkillNames"].ToString();

                            item.MatchedSkillType =
                                dr["MatchedSkillType"] == DBNull.Value
                                    ? ""
                                    : dr["MatchedSkillType"].ToString();

                            item.CApply =
                                dr["CApply"] == DBNull.Value
                                    ? null
                                    : Convert.ToInt32(dr["CApply"]);

                            item.Status =
                                dr["Status"] == DBNull.Value
                                    ? ""
                                    : dr["Status"].ToString();

                            item.FinalStatus =
                                dr["FinalStatus"] == DBNull.Value
                                    ? ""
                                    : dr["FinalStatus"].ToString();

                            item.Comment =
                                dr["Comment"] == DBNull.Value
                                    ? ""
                                    : dr["Comment"].ToString();

                            trainees.Add(item);
                        }
                    }
                }
            }

            // =====================================================
            // SEND DATA TO VIEW
            // =====================================================

            ViewBag.PostID = id;

            // If orgCode was passed in URL, use it.
            // Otherwise use session OrgID.
            ViewBag.OrgCode = string.IsNullOrWhiteSpace(orgCode) ? orgID.ToString() : orgCode;

            return View(trainees);
        }
        #endregion

        #region "Shortlist/Reject the Candidate"
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UpdateCandidateStatus(int candidateId, int postId, int status)
        {
            // =====================================================
            // ORGANIZATION LOGIN CHECK
            // =====================================================
            int? sessionOrgID = HttpContext.Session.GetInt32("OrgID");
            if (sessionOrgID == null)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }
            int orgID = sessionOrgID.Value;
            // =====================================================
            // ONLY ALLOW
            // 1 = Shortlisted
            // 2 = Rejected
            // =====================================================
            if (status != 1 && status != 2)
            {
                return RedirectToAction("EligibleTrainees", new { id = postId });
            }
            string connectionString = _configuration.GetConnectionString("DefaultConnection")!;
            using (SqlConnection con = new SqlConnection(connectionString))
            {
                using (SqlCommand cmd = new SqlCommand("SP_UpdateOrgCandidateStatus", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.Add("@CandidateID", SqlDbType.Int).Value = candidateId;
                    cmd.Parameters.Add("@PostID", SqlDbType.Int).Value = postId;
                    cmd.Parameters.Add("@OrganizationID", SqlDbType.Int).Value = orgID;
                    cmd.Parameters.Add("@Status", SqlDbType.Int).Value = status;
                    con.Open();
                    cmd.ExecuteNonQuery();
                }
            }

            return RedirectToAction("EligibleTrainees", new { id = postId });
        }

        #endregion

        #region "Update Final Selection Status"

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UpdateCandidateFinalStatus(int candidateId, int postId, int finalStatus, int comment)
        {
            // =====================================================
            // ORGANIZATION LOGIN CHECK
            // =====================================================

            int? sessionOrgID = HttpContext.Session.GetInt32("OrgID");
            if (sessionOrgID == null)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }
            int orgID = sessionOrgID.Value;

            // =====================================================
            // VALIDATE FINAL STATUS
            // 0 = Select
            // 1 = Hold
            // 2 = Rejected
            // 3 = Shortlisted
            // =====================================================
            if (finalStatus < 1 || finalStatus > 3)
            {
                return RedirectToAction("EligibleTrainees", new { id = postId, orgCode = orgID });
            }

            // =====================================================
            // VALIDATE COMMENT ACCORDING TO FINAL STATUS
            // =====================================================

            bool validComment = false;
            if (finalStatus == 1)
            {
                // Hold
                // Only:
                // 1 = On Hold May Consider

                validComment = comment == 1;
            }
            else if (finalStatus == 2)
            {
                // Rejected
                // 0 = Select
                // 1 = Skills not Up to the mark
                // 2 = High Expectations
                // 3 = Other

                validComment = comment >= 0 && comment <= 3;
            }
            else if (finalStatus == 3)
            {
                // Shortlisted
                // 0 = Select
                // 1 = OL under Process
                validComment = comment == 0 || comment == 1;
            }

            if (!validComment)
            {
                return RedirectToAction("EligibleTrainees", new { id = postId, orgCode = orgID });
            }

            // =====================================================
            // UPDATE DATABASE
            // =====================================================
            string connectionString = _configuration.GetConnectionString("DefaultConnection")!;
            using (SqlConnection con = new SqlConnection(connectionString))
            {
                using (SqlCommand cmd = new SqlCommand("SP_UpdateOrgCandidateFinalStatus", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.Add("@CandidateID", SqlDbType.Int).Value = candidateId;

                    cmd.Parameters.Add(
                        "@PostID",
                        SqlDbType.Int).Value =
                        postId;

                    cmd.Parameters.Add(
                        "@OrganizationID",
                        SqlDbType.Int).Value =
                        orgID;

                    cmd.Parameters.Add(
                        "@FinalStatus",
                        SqlDbType.Int).Value =
                        finalStatus;

                    cmd.Parameters.Add(
                        "@Comment",
                        SqlDbType.Int).Value =
                        comment;

                    con.Open();
                    cmd.ExecuteNonQuery();
                }
            }


            // =====================================================
            // BACK TO ELIGIBLE TRAINEES
            // =====================================================

            return RedirectToAction("EligibleTrainees", new { id = postId, orgCode = orgID });
        }

        #endregion

        #region "Selected Trainees"

        [HttpGet]
        [Route("Organization/SelectedTrainees")]
        public IActionResult SelectedTrainees(string? orgCode)
        {
            // =====================================================
            // GET ORGANIZATION ID FROM SESSION
            // =====================================================

            int? sessionOrgID = HttpContext.Session.GetInt32("OrgID");

            if (sessionOrgID == null)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }

            int orgID = sessionOrgID.Value;

            List<OrgFinalSelectionM> selectedTrainees =
                new List<OrgFinalSelectionM>();

            // =====================================================
            // GET SELECTED TRAINEES
            // =====================================================

            using (SqlConnection con = new SqlConnection(_configuration.GetConnectionString("DefaultConnection")))
            {
                using (SqlCommand cmd = new SqlCommand(
                    "SP_GetOrgFinalSelection", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;

                    cmd.Parameters.Add("@OrgID", SqlDbType.Int)
                        .Value = orgID;

                    con.Open();

                    using (SqlDataReader dr = cmd.ExecuteReader())
                    {
                        while (dr.Read())
                        {
                            OrgFinalSelectionM item =
                                new OrgFinalSelectionM();

                            item.SrNo =
                                dr["SrNo"] == DBNull.Value
                                    ? 0
                                    : Convert.ToInt32(dr["SrNo"]);

                            item.FinalSelectionID =
                                dr["FinalSelectionID"] == DBNull.Value
                                    ? 0
                                    : Convert.ToInt32(dr["FinalSelectionID"]);

                            item.OrganizationID =
                                dr["OrganizationID"] == DBNull.Value
                                    ? 0
                                    : Convert.ToInt32(dr["OrganizationID"]);

                            item.CandidateID =
                                dr["CandidateID"] == DBNull.Value
                                    ? 0
                                    : Convert.ToInt32(dr["CandidateID"]);

                            item.PostID =
                                dr["PostID"] == DBNull.Value
                                    ? 0
                                    : Convert.ToInt32(dr["PostID"]);

                            item.PostDate =
                                dr["PostDate"] == DBNull.Value
                                    ? null
                                    : Convert.ToDateTime(dr["PostDate"]);

                            item.PositionName =
                                dr["PositionName"] == DBNull.Value
                                    ? ""
                                    : dr["PositionName"].ToString();

                            item.TraineeName =
                                dr["TraineeName"] == DBNull.Value
                                    ? ""
                                    : dr["TraineeName"].ToString();

                            item.EmailID =
                                dr["EmailID"] == DBNull.Value
                                    ? ""
                                    : dr["EmailID"].ToString();

                            item.TraineeSkills =
                                dr["TraineeSkills"] == DBNull.Value
                                    ? ""
                                    : dr["TraineeSkills"].ToString();

                            item.ResumeCandidateID =
                                dr["ResumeCandidateID"] == DBNull.Value
                                    ? 0
                                    : Convert.ToInt32(
                                        dr["ResumeCandidateID"]);

                            selectedTrainees.Add(item);
                        }
                    }
                }
            }

            // =====================================================
            // ORGANIZATION CODE
            // =====================================================

            ViewBag.OrgCode = string.IsNullOrWhiteSpace(orgCode)
                ? orgID.ToString()
                : orgCode;

            ViewBag.OrganizationID = orgID;

            // =====================================================
            // TOTAL SELECTED TRAINEES
            // =====================================================

            ViewBag.TotalSelectedTrainees =
                selectedTrainees.Count;

            return View(selectedTrainees);
        }

        #endregion

        // khushi 01-10-26
        [HttpGet]
        public IActionResult RepostOrgPost(int id)
        {
            int? sessionOrgID = HttpContext.Session.GetInt32("OrgID");

            if (sessionOrgID == null)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }

            int orgID = sessionOrgID.Value;

            OrgPostM model = new OrgPostM();

            string connectionString =
                _configuration.GetConnectionString("DefaultConnection")!;

            using (SqlConnection con = new SqlConnection(connectionString))
            using (SqlCommand cmd = new SqlCommand(@"
SELECT
    nID,
    nOrgID,
    nPositionID,
    nRequiredTrainees,
    nGenderID,
    nMinimumQualificationID,
       sCountryName,
        sStateName,
        nCityName,
    sWorkingHours,
    nInternshipTypeID,
    sWorkingShift,
    nInternshipFellowshipTypeID,
    sTotalCharges,
    sCurrency,
    nTrainingInvolvedID,
    nInternshipDurationID,
    dStartDate,
    dCompletionDate,
    nInternshipModeID,
    sDivyang,
    sLanguageKnown,
    sWorkingDays,
    sFacilities,
    sMedicalSkills,
    sTechnicalSkills,
    sNonTechnicalSkills
FROM tblPost
WHERE nID = @nID
  AND nOrgID = @nOrgID", con))
            {
                cmd.Parameters.Add("@nID", SqlDbType.Int).Value = id;
                cmd.Parameters.Add("@nOrgID", SqlDbType.Int).Value = orgID;

                con.Open();

                using (SqlDataReader dr = cmd.ExecuteReader())
                {
                    if (!dr.Read())
                    {
                        return NotFound("Post not found.");
                    }

                    model.nID =
                        Convert.ToInt32(dr["nID"]);

                    model.nOrgID =
                        Convert.ToInt32(dr["nOrgID"]);

                    model.nPositionID =
                        Convert.ToInt32(dr["nPositionID"]);

                    model.nRequiredTrainees =
                        Convert.ToInt32(dr["nRequiredTrainees"]);

                    model.nGenderID =
                        Convert.ToInt32(dr["nGenderID"]);

                    model.nMinimumQualificationID =
                        Convert.ToInt32(dr["nMinimumQualificationID"]);

                    model.sCountryName =
               dr["sCountryName"] == DBNull.Value
                   ? ""
                   : dr["sCountryName"].ToString()!;

                    model.sStateName =
                        dr["sStateName"] == DBNull.Value
                            ? ""
                            : dr["sStateName"].ToString()!;

                    model.nCityName =
                        dr["nCityName"] == DBNull.Value
                            ? ""
                            : dr["nCityName"].ToString()!;

                    model.sWorkingHours =
                        dr["sWorkingHours"] == DBNull.Value
                            ? ""
                            : dr["sWorkingHours"].ToString()!;

                    model.nInternshipTypeID =
                        Convert.ToInt32(dr["nInternshipTypeID"]);

                    model.sWorkingShift =
                        dr["sWorkingShift"] == DBNull.Value
                            ? ""
                            : dr["sWorkingShift"].ToString()!;

                    model.nInternshipFellowshipTypeID =
                        Convert.ToInt32(dr["nInternshipFellowshipTypeID"]);

                    if (dr["sTotalCharges"] != DBNull.Value)
                    {
                        model.sTotalCharges =
                            Convert.ToDecimal(dr["sTotalCharges"]);
                    }

                    model.sCurrency =
                        dr["sCurrency"] == DBNull.Value
                            ? ""
                            : dr["sCurrency"].ToString()!;

                    model.nTrainingInvolvedID =
                        Convert.ToInt32(dr["nTrainingInvolvedID"]);

                    model.nInternshipDurationID =
                        Convert.ToInt32(dr["nInternshipDurationID"]);

                    model.dStartDate =
                        Convert.ToDateTime(dr["dStartDate"]);

                    model.dCompletionDate =
                        Convert.ToDateTime(dr["dCompletionDate"]);

                    model.nInternshipModeID =
                        Convert.ToInt32(dr["nInternshipModeID"]);

                    model.sDivyang =
                        dr["sDivyang"] == DBNull.Value
                            ? ""
                            : dr["sDivyang"].ToString()!;

                    model.sLanguageKnown =
                        dr["sLanguageKnown"] == DBNull.Value
                            ? ""
                            : dr["sLanguageKnown"].ToString()!;

                    model.sWorkingDays =
                        dr["sWorkingDays"] == DBNull.Value
                            ? ""
                            : dr["sWorkingDays"].ToString()!;

                    model.sFacilities =
                        dr["sFacilities"] == DBNull.Value
                            ? ""
                            : dr["sFacilities"].ToString()!;

                    model.sMedicalSkills =
                        dr["sMedicalSkills"] == DBNull.Value
                            ? ""
                            : dr["sMedicalSkills"].ToString()!;

                    model.sTechnicalSkills =
                        dr["sTechnicalSkills"] == DBNull.Value
                            ? ""
                            : dr["sTechnicalSkills"].ToString()!;

                    model.sNonTechnicalSkills =
                        dr["sNonTechnicalSkills"] == DBNull.Value
                            ? ""
                            : dr["sNonTechnicalSkills"].ToString()!;
                }
            }

            // Convert comma-separated values into checkbox lists
            if (!string.IsNullOrWhiteSpace(model.sWorkingDays))
            {
                model.WorkingDays =
                    model.sWorkingDays
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => x.Trim())
                        .ToList();
            }

            if (!string.IsNullOrWhiteSpace(model.sFacilities))
            {
                model.Facilities =
                    model.sFacilities
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => x.Trim())
                        .ToList();
            }

            if (!string.IsNullOrWhiteSpace(model.sTechnicalSkills))
            {
                model.TechnicalSkillIDs =
                    model.sTechnicalSkills
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => int.Parse(x.Trim()))
                        .ToList();
            }

            if (!string.IsNullOrWhiteSpace(model.sMedicalSkills))
            {
                model.MedicalSkillIDs =
                    model.sMedicalSkills
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => int.Parse(x.Trim()))
                        .ToList();
            }

            if (!string.IsNullOrWhiteSpace(model.sNonTechnicalSkills))
            {
                model.NonTechnicalSkillIDs =
                    model.sNonTechnicalSkills
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => int.Parse(x.Trim()))
                        .ToList();
            }

            return View(model);
        }

        // khushi 01-10-26
        [HttpPost]
        public IActionResult RepostOrgPost(OrgPostM model)
        {
            try
            {
                string? connectionString = _configuration.GetConnectionString("DefaultConnection");
                int? OrgID = HttpContext.Session.GetInt32("OrgID");

                if (OrgID == null || OrgID <= 0)
                {
                    TempData["Error"] = "Organization session expired. Please login again.";
                    return RedirectToAction("RepostOrgPost", "Organization");
                }

                if (string.IsNullOrWhiteSpace(connectionString))
                {
                    return Json(new
                    {
                        success = false,
                        message = "Database connection string not found."
                    });
                }
                using SqlConnection con = new SqlConnection(connectionString);
                using SqlCommand cmd = new SqlCommand("SP_AddOrgRePost", con);
                cmd.CommandType = CommandType.StoredProcedure;

                // =====================================================
                // ROLE DETAILS
                // =====================================================

                cmd.Parameters.AddWithValue("@nPositionID", model.nPositionID);
                cmd.Parameters.AddWithValue("@nRequiredTrainees", model.nRequiredTrainees);
                cmd.Parameters.AddWithValue("@nGenderID", model.nGenderID);
                cmd.Parameters.AddWithValue("@nMinimumQualificationID", model.nMinimumQualificationID);

                // =====================================================
                // LOCATION
                // =====================================================

                // COUNTRY NAME
                // Example: India

                cmd.Parameters.AddWithValue("@sCountryName", string.IsNullOrWhiteSpace(model.sCountryName)
                        ? DBNull.Value : model.sCountryName);


                // STATE NAME
                // Example: Maharashtra

                cmd.Parameters.AddWithValue("@sStateName", string.IsNullOrWhiteSpace(model.sStateName)
                        ? DBNull.Value
                        : model.sStateName);


                // CITY NAME
                // Example: Pune

                cmd.Parameters.AddWithValue(
                    "@nCityName",
                    string.IsNullOrWhiteSpace(model.nCityName)
                        ? DBNull.Value
                        : model.nCityName);


                // =====================================================
                // WORKING HOURS
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@sWorkingHours",
                    string.IsNullOrWhiteSpace(model.sWorkingHours)
                        ? DBNull.Value
                        : model.sWorkingHours);


                // =====================================================
                // WORK TERMS
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@nInternshipTypeID",
                    model.nInternshipTypeID);

                cmd.Parameters.AddWithValue(
                    "@sWorkingShift",
                    string.IsNullOrWhiteSpace(model.sWorkingShift)
                        ? DBNull.Value
                        : model.sWorkingShift);

                cmd.Parameters.AddWithValue(
                    "@nInternshipFellowshipTypeID",
                    model.nInternshipFellowshipTypeID);

                //cmd.Parameters.AddWithValue(
                //    "@sTotalCharges",
                //    model.sTotalCharges.HasValue
                //        ? model.sTotalCharges.Value
                //        : DBNull.Value);

                cmd.Parameters.AddWithValue("@sTotalCharges", model.sTotalCharges.HasValue
        ? model.sTotalCharges.Value : 0);

                cmd.Parameters.AddWithValue(
         "@sCurrency",
         string.IsNullOrWhiteSpace(model.sCurrency)
             ? "NA"
             : model.sCurrency.Trim());


                // =====================================================
                // DURATION
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@nTrainingInvolvedID",
                    model.nTrainingInvolvedID);

                cmd.Parameters.AddWithValue(
                    "@nInternshipDurationID",
                    model.nInternshipDurationID);

                cmd.Parameters.AddWithValue(
                    "@dStartDate",
                    model.dStartDate);

                cmd.Parameters.AddWithValue(
                    "@dCompletionDate",
                    model.dCompletionDate);


                // =====================================================
                // MODE
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@nInternshipModeID",
                    model.nInternshipModeID);

                cmd.Parameters.AddWithValue(
                    "@sDivyang",
                    string.IsNullOrWhiteSpace(model.sDivyang)
                        ? DBNull.Value
                        : model.sDivyang);

                cmd.Parameters.AddWithValue(
                    "@sLanguageKnown",
                    string.IsNullOrWhiteSpace(model.sLanguageKnown)
                        ? DBNull.Value
                        : model.sLanguageKnown);


                // =====================================================
                // WORKING DAYS / FACILITIES
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@sWorkingDays",
                    string.IsNullOrWhiteSpace(model.sWorkingDays)
                        ? DBNull.Value
                        : model.sWorkingDays);

                cmd.Parameters.AddWithValue(
                    "@sFacilities",
                    string.IsNullOrWhiteSpace(model.sFacilities)
                        ? DBNull.Value
                        : model.sFacilities);


                // =====================================================
                // SKILLS
                // =====================================================

                cmd.Parameters.AddWithValue(
                    "@sMedicalSkills",
                    string.IsNullOrWhiteSpace(model.sMedicalSkills)
                        ? DBNull.Value
                        : model.sMedicalSkills);

                cmd.Parameters.AddWithValue(
                    "@sTechnicalSkills",
                    string.IsNullOrWhiteSpace(model.sTechnicalSkills)
                        ? DBNull.Value
                        : model.sTechnicalSkills);

                cmd.Parameters.AddWithValue(
                    "@sNonTechnicalSkills",
                    string.IsNullOrWhiteSpace(model.sNonTechnicalSkills)
                        ? DBNull.Value
                        : model.sNonTechnicalSkills);


                // =====================================================
                // ORGANIZATION
                // =====================================================

                // TEMPORARY
                // Change this to your logged-in organization session ID.

                cmd.Parameters.AddWithValue(
                    "@nOrgID", OrgID);


                // =====================================================
                // EXECUTE
                // =====================================================

                con.Open();

                object? result = cmd.ExecuteScalar();

                int newPostID =
                    result != null &&
                    result != DBNull.Value
                        ? Convert.ToInt32(result)
                        : 0;


                //return Json(new
                //{
                //    success = true,
                //    message = "Create Post added successfully.",
                //    nID = newPostID
                //});
                return RedirectToAction("ViewOrgPost", "Organization", new { id = newPostID });
            }
            catch (Exception ex)
            {
                return Json(new
                {
                    success = false,
                    message = ex.Message
                });
            }
        }


        //khushi 01-10-26
        [HttpGet]
        [Route("Organization/OrgPreviousPost/{id}")]
        public IActionResult OrgPreviousPost(string? id)
        {
            int? sessionOrgID = HttpContext.Session.GetInt32("OrgID");

            if (!sessionOrgID.HasValue)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }

            int orgID = sessionOrgID.Value;

            string? orgCode = GetOrganizationCode();

            // IMPORTANT: Use List instead of single OrgPostM
            List<OrgPostM> posts = new List<OrgPostM>();

            try
            {
                using (SqlConnection con = new SqlConnection(
                    _configuration.GetConnectionString("DefaultConnection")))
                {
                    using (SqlCommand cmd = new SqlCommand(
                        "SP_GetOrganizationRepostList", con))
                    {
                        cmd.CommandType = CommandType.StoredProcedure;

                        cmd.Parameters.Add("@nOrgID", SqlDbType.Int).Value = orgID;

                        con.Open();

                        using (SqlDataReader dr = cmd.ExecuteReader())
                        {
                            // Read ALL records
                            while (dr.Read())
                            {
                                OrgPostM item = new OrgPostM();

                                item.nID = dr["nID"] == DBNull.Value
                                    ? 0 : Convert.ToInt32(dr["nID"]);

                                item.nPositionID = dr["nPositionID"] == DBNull.Value
                                    ? 0 : Convert.ToInt32(dr["nPositionID"]);

                                item.sPositionName = dr["sPositionName"]?.ToString() ?? "";

                                item.nRequiredTrainees = dr["nRequiredTrainees"] == DBNull.Value
                                    ? 0 : Convert.ToInt32(dr["nRequiredTrainees"]);

                                item.nGenderID = dr["nGenderID"] == DBNull.Value
                                    ? 0 : Convert.ToInt32(dr["nGenderID"]);

                                item.sGenderName = dr["sGenderName"]?.ToString() ?? "";

                                item.nMinimumQualificationID =
                                    dr["nMinimumQualificationID"] == DBNull.Value
                                    ? 0 : Convert.ToInt32(dr["nMinimumQualificationID"]);

                                item.sMinimumQualificationName =
                                    dr["sMinimumQualificationName"]?.ToString() ?? "";

                                item.sCountryName = dr["sCountryName"]?.ToString() ?? "";

                                item.sStateName = dr["sStateName"]?.ToString() ?? "";

                                item.sCityName = dr["nCityName"]?.ToString() ?? "";

                                item.nCityName = item.sCityName;

                                item.sWorkingHours = dr["sWorkingHours"]?.ToString() ?? "";

                                item.nInternshipTypeID =
                                    dr["nInternshipTypeID"] == DBNull.Value
                                    ? 0 : Convert.ToInt32(dr["nInternshipTypeID"]);

                                item.sInternshipTypeName =
                                    dr["sInternshipTypeName"]?.ToString() ?? "";

                                item.sWorkingShift = dr["sWorkingShift"]?.ToString() ?? "";

                                item.nInternshipFellowshipTypeID =
                                    dr["nInternshipFellowshipTypeID"] == DBNull.Value
                                    ? 0 : Convert.ToInt32(dr["nInternshipFellowshipTypeID"]);

                                item.sInternshipFellowshipTypeName =
                                    dr["sInternshipFellowshipTypeName"]?.ToString() ?? "";

                                item.sTotalCharges =
                                    dr["sTotalCharges"] == DBNull.Value
                                    ? null : Convert.ToDecimal(dr["sTotalCharges"]);

                                item.sCurrency = dr["sCurrency"]?.ToString() ?? "";

                                item.nTrainingInvolvedID =
                                    dr["nTrainingInvolvedID"] == DBNull.Value
                                    ? 0 : Convert.ToInt32(dr["nTrainingInvolvedID"]);

                                item.sTrainingInvolvedName =
                                    dr["sTrainingInvolvedName"]?.ToString() ?? "";

                                item.nInternshipDurationID =
                                    dr["nInternshipDurationID"] == DBNull.Value
                                    ? 0 : Convert.ToInt32(dr["nInternshipDurationID"]);

                                item.sInternshipDurationName =
                                    dr["sInternshipDurationName"]?.ToString() ?? "";

                                item.dStartDate =
                                    dr["dStartDate"] == DBNull.Value
                                    ? null : Convert.ToDateTime(dr["dStartDate"]);

                                item.dCompletionDate =
                                    dr["dCompletionDate"] == DBNull.Value
                                    ? DateTime.MinValue
                                    : Convert.ToDateTime(dr["dCompletionDate"]);

                                item.nInternshipModeID =
                                    dr["nInternshipModeID"] == DBNull.Value
                                    ? 0 : Convert.ToInt32(dr["nInternshipModeID"]);

                                item.sInternshipModeName =
                                    dr["sInternshipModeName"]?.ToString() ?? "";

                                item.sDivyang = dr["sDivyang"]?.ToString() ?? "";

                                item.sLanguageKnown = dr["sLanguageKnown"]?.ToString() ?? "";

                                item.sWorkingDays = dr["sWorkingDays"]?.ToString() ?? "";

                                item.sFacilities = dr["sFacilities"]?.ToString() ?? "";

                                item.sTechnicalSkills =
                                    dr["sTechnicalSkills"]?.ToString() ?? "";

                                item.sMedicalSkills =
                                    dr["sMedicalSkills"]?.ToString() ?? "";

                                item.sNonTechnicalSkills =
                                    dr["sNonTechnicalSkills"]?.ToString() ?? "";

                                item.dRegisterDate =
                                    dr["dRegisterDate"] == DBNull.Value
                                    ? null : Convert.ToDateTime(dr["dRegisterDate"]);

                                item.dModDate =
                                    dr["dModDate"] == DBNull.Value
                                    ? null : Convert.ToDateTime(dr["dModDate"]);

                                item.nBit =
                                    dr["nBit"] != DBNull.Value &&
                                    Convert.ToBoolean(dr["nBit"]);

                                item.nSABit =
                                    dr["nSABit"] != DBNull.Value &&
                                    Convert.ToBoolean(dr["nSABit"]);

                                item.nOrgID =
                                    dr["nOrgID"] == DBNull.Value
                                    ? 0 : Convert.ToInt32(dr["nOrgID"]);

                                // Organization security
                                if (item.nOrgID == orgID)
                                {
                                    posts.Add(item);
                                }
                            }
                        }
                    }
                }

                ViewBag.OrgCode = orgCode;

                // Return LIST to the View
                return View(posts);
            }
            catch (Exception ex)
            {
                TempData["Error"] = ex.Message;

                return RedirectToAction(
                    "OrgPreviousPost",
                    "Organization",
                    new { id = orgCode });
            }
        }
        // //khushi 01-10-26
        // [HttpGet]
        // [Route("Organization/OrgPreviousPost/{id}")]
        // public IActionResult OrgPreviousPost(string? id)
        // {
        //     int? sessionOrgID = HttpContext.Session.GetInt32("OrgID");

        //     if (!sessionOrgID.HasValue)
        //     {
        //         return RedirectToAction("OrganizationLogin", "Account");
        //     }

        //     int orgID = sessionOrgID.Value;

        //     string? orgCode = GetOrganizationCode();

        //     OrgPostM item = null;

        //     try
        //     {
        //         using (SqlConnection con = new SqlConnection(
        //             _configuration.GetConnectionString("DefaultConnection")))
        //         {
        //             using (SqlCommand cmd = new SqlCommand("SP_GetOrganizationRepostList", con))
        //             {
        //                 cmd.CommandType = CommandType.StoredProcedure;

        //                 cmd.Parameters.Add("@nOrgID", SqlDbType.Int).Value = orgID;
        //                 //cmd.Parameters.Add("@nID", SqlDbType.Int).Value = id;

        //                 con.Open();

        //                 using (SqlDataReader dr = cmd.ExecuteReader())
        //                 {
        //                     if (dr.Read())
        //                     {
        //                         item = new OrgPostM();

        //                         item.nID = dr["nID"] == DBNull.Value
        //                             ? 0
        //                             : Convert.ToInt32(dr["nID"]);

        //                         item.nPositionID = dr["nPositionID"] == DBNull.Value
        //                             ? 0
        //                             : Convert.ToInt32(dr["nPositionID"]);

        //                         item.sPositionName =
        //                             dr["sPositionName"]?.ToString() ?? "";

        //                         item.nRequiredTrainees =
        //                             dr["nRequiredTrainees"] == DBNull.Value
        //                             ? 0
        //                             : Convert.ToInt32(dr["nRequiredTrainees"]);

        //                         item.nGenderID =
        //                             dr["nGenderID"] == DBNull.Value
        //                             ? 0
        //                             : Convert.ToInt32(dr["nGenderID"]);

        //                         item.sGenderName =
        //                             dr["sGenderName"]?.ToString() ?? "";

        //                         item.nMinimumQualificationID =
        //                             dr["nMinimumQualificationID"] == DBNull.Value
        //                             ? 0
        //                             : Convert.ToInt32(
        //                                 dr["nMinimumQualificationID"]);

        //                         item.sMinimumQualificationName =
        //                             dr["sMinimumQualificationName"]?.ToString() ?? "";

        //                         item.sCountryName =
        //                             dr["sCountryName"]?.ToString() ?? "";

        //                         item.sStateName =
        //                             dr["sStateName"]?.ToString() ?? "";

        //                         item.nCityName =
        //                             dr["nCityName"]?.ToString() ?? "";

        //                         item.sWorkingHours =
        //                             dr["sWorkingHours"]?.ToString() ?? "";

        //                         item.nInternshipTypeID =
        //                             dr["nInternshipTypeID"] == DBNull.Value
        //                             ? 0
        //                             : Convert.ToInt32(
        //                                 dr["nInternshipTypeID"]);

        //                         item.sInternshipTypeName =
        //                             dr["sInternshipTypeName"]?.ToString() ?? "";

        //                         item.sWorkingShift =
        //                             dr["sWorkingShift"]?.ToString() ?? "";

        //                         item.nInternshipFellowshipTypeID =
        //                             dr["nInternshipFellowshipTypeID"] == DBNull.Value
        //                             ? 0
        //                             : Convert.ToInt32(
        //                                 dr["nInternshipFellowshipTypeID"]);

        //                         item.sInternshipFellowshipTypeName =
        //                             dr["sInternshipFellowshipTypeName"]?.ToString() ?? "";

        //                         item.sTotalCharges =
        //                             dr["sTotalCharges"] == DBNull.Value
        //                             ? null
        //                             : Convert.ToDecimal(dr["sTotalCharges"]);

        //                         item.sCurrency =
        //                             dr["sCurrency"]?.ToString() ?? "";

        //                         item.nTrainingInvolvedID =
        //                             dr["nTrainingInvolvedID"] == DBNull.Value
        //                             ? 0
        //                             : Convert.ToInt32(
        //                                 dr["nTrainingInvolvedID"]);

        //                         item.sTrainingInvolvedName =
        //                             dr["sTrainingInvolvedName"]?.ToString() ?? "";

        //                         item.nInternshipDurationID =
        //                             dr["nInternshipDurationID"] == DBNull.Value
        //                             ? 0
        //                             : Convert.ToInt32(
        //                                 dr["nInternshipDurationID"]);

        //                         item.sInternshipDurationName =
        //                             dr["sInternshipDurationName"]?.ToString() ?? "";

        //                         item.dStartDate =
        //                             dr["dStartDate"] == DBNull.Value
        //                             ? DateTime.MinValue
        //                             : Convert.ToDateTime(dr["dStartDate"]);

        //                         item.dCompletionDate =
        //                             dr["dCompletionDate"] == DBNull.Value
        //                             ? DateTime.MinValue
        //                             : Convert.ToDateTime(dr["dCompletionDate"]);

        //                         item.nInternshipModeID =
        //                             dr["nInternshipModeID"] == DBNull.Value
        //                             ? 0
        //                             : Convert.ToInt32(
        //                                 dr["nInternshipModeID"]);

        //                         item.sInternshipModeName =
        //                             dr["sInternshipModeName"]?.ToString() ?? "";

        //                         item.sDivyang =
        //                             dr["sDivyang"]?.ToString() ?? "";

        //                         item.sLanguageKnown =
        //                             dr["sLanguageKnown"]?.ToString() ?? "";

        //                         item.sWorkingDays =
        //                             dr["sWorkingDays"]?.ToString() ?? "";

        //                         item.sFacilities =
        //                             dr["sFacilities"]?.ToString() ?? "";

        //                         item.sTechnicalSkills =
        //                             dr["sTechnicalSkills"]?.ToString() ?? "";

        //                         item.sMedicalSkills =
        //                             dr["sMedicalSkills"]?.ToString() ?? "";

        //                         item.sNonTechnicalSkills =
        //                             dr["sNonTechnicalSkills"]?.ToString() ?? "";

        //                         item.dRegisterDate =
        //                             dr["dRegisterDate"] == DBNull.Value
        //                             ? null
        //                             : Convert.ToDateTime(dr["dRegisterDate"]);

        //                         item.dModDate =
        //                             dr["dModDate"] == DBNull.Value
        //                             ? null
        //                             : Convert.ToDateTime(dr["dModDate"]);

        //                         item.nBit =
        //                             dr["nBit"] != DBNull.Value &&
        //                             Convert.ToBoolean(dr["nBit"]);

        //                         item.nSABit =
        //                             dr["nSABit"] != DBNull.Value &&
        //                             Convert.ToBoolean(dr["nSABit"]);

        //                         item.nOrgID =
        //                             dr["nOrgID"] == DBNull.Value
        //                             ? 0
        //                             : Convert.ToInt32(dr["nOrgID"]);
        //                     }
        //                 }
        //             }
        //         }

        //         // =====================================================
        //         // POST NOT FOUND / NOT EXPIRED
        //         // =====================================================

        //         if (item == null)
        //         {
        //             TempData["Error"] = "Post not found or this post has not expired yet.";

        //             return RedirectToAction(
        //"OrgPreviousPost",
        //"Organization",
        //new { id = GetOrganizationCode() });
        //         }

        //         // =====================================================
        //         // ORGANIZATION SECURITY
        //         // =====================================================

        //         if (item.nOrgID != orgID)
        //         {
        //             TempData["Error"] =
        //                 "You are not authorized to repost this post.";

        //             return RedirectToAction(
        //"OrgPreviousPost",
        //"Organization",
        //new { id = GetOrganizationCode() });
        //         }

        //         // =====================================================
        //         // REPOST INFORMATION
        //         // =====================================================

        //         ViewBag.RepostPostID = item.nID;

        //         ViewBag.ExpiryDate =
        //             item.dRegisterDate.HasValue
        //             ? item.dRegisterDate.Value.AddMonths(3)
        //             : (DateTime?)null;

        //         ViewBag.IsRepost = true;

        //         // =====================================================
        //         // IMPORTANT
        //         // GO TO REPOST VIEW
        //         // NOT CreatePostNew
        //         // =====================================================

        //         return View(item);
        //     }
        //     catch (Exception ex)
        //     {
        //         TempData["Error"] = ex.Message;

        //         return RedirectToAction(
        //"OrgPreviousPost",
        //"Organization",
        //new { id = GetOrganizationCode() });
        //     }
        // }


        [HttpPost]
        [Route("Organization/ToggleOrgPreviousPostStatus")]
        public void ToggleOrgPreviousPostStatus(int id)
        {
            int? sessionOrgID = HttpContext.Session.GetInt32("OrgID");

            if (!sessionOrgID.HasValue)
            {
                return;
            }

            int orgID = sessionOrgID.Value;

            using (SqlConnection con = new SqlConnection(
                _configuration.GetConnectionString("DefaultConnection")))
            {
                using (SqlCommand cmd = new SqlCommand(@"
    UPDATE tblPost
    SET nBit = CASE
                WHEN ISNULL(nBit, 0) = 1 THEN 0
                ELSE 1
               END
    WHERE nID = @nID
      AND nOrgID = @nOrgID", con))
                {
                    cmd.Parameters.Add("@nID", SqlDbType.Int).Value = id;
                    cmd.Parameters.Add("@nOrgID", SqlDbType.Int).Value = orgID;

                    con.Open();
                    cmd.ExecuteNonQuery();
                }
            }
        }

        //khushi 03-10-26
        //[HttpGet]
        //[Route("Organization/ViewOrgProfile/{id}")]
        //public IActionResult ViewOrgProfile(string id)
        //{
        //    // =====================================================
        //    // VALIDATE ORGANIZATION CODE
        //    // =====================================================

        //    if (string.IsNullOrWhiteSpace(id))
        //        return NotFound();

        //    if (!IsValidOrganizationCode(id))
        //        return NotFound();


        //    // =====================================================
        //    // GET ORGANIZATION ID FROM ORGANIZATION CODE
        //    // Example: OR07082601 -> 01
        //    // =====================================================

        //    if (id.Length < 2 ||
        //        !int.TryParse(
        //            id.Substring(id.Length - 2),
        //            out int orgId) ||
        //        orgId <= 0)
        //    {
        //        return NotFound();
        //    }


        //    // =====================================================
        //    // CONNECTION STRING
        //    // =====================================================

        //    string? connectionString =
        //        _configuration.GetConnectionString(
        //            "DefaultConnection");

        //    if (string.IsNullOrWhiteSpace(connectionString))
        //    {
        //        return StatusCode(
        //            500,
        //            "Database connection string not found.");
        //    }


        //    // =====================================================
        //    // ORGANIZATION PROFILE MODEL
        //    // =====================================================

        //    OrgProfile? model = null;


        //    // =====================================================
        //    // DATABASE
        //    // =====================================================

        //    using (SqlConnection cn =
        //           new SqlConnection(connectionString))
        //    {
        //        using (SqlCommand cmd =
        //               new SqlCommand(
        //                   "SP_GetOrganizationProfile",
        //                   cn))
        //        {
        //            cmd.CommandType =
        //                CommandType.StoredProcedure;


        //            // =================================================
        //            // ORGANIZATION ID
        //            // =================================================

        //            cmd.Parameters.Add(
        //                "@nOrgID",
        //                SqlDbType.Int
        //            ).Value = orgId;


        //            // =================================================
        //            // OPEN CONNECTION
        //            // =================================================

        //            cn.Open();


        //            // =================================================
        //            // READ DATA
        //            // =================================================

        //            using (SqlDataReader dr =
        //                   cmd.ExecuteReader())
        //            {
        //                if (dr.Read())
        //                {
        //                    model = new OrgProfile
        //                    {
        //                        // =====================================
        //                        // BASIC INFORMATION
        //                        // =====================================

        //                        nID =
        //                            dr["nID"] != DBNull.Value
        //                                ? Convert.ToInt32(
        //                                    dr["nID"])
        //                                : 0,

        //                        nOrgID =
        //                            dr["nOrgID"] != DBNull.Value
        //                                ? Convert.ToInt32(
        //                                    dr["nOrgID"])
        //                                : orgId,


        //                        // =====================================
        //                        // ORGANIZATION NAME
        //                        // DATABASE = sName
        //                        // MODEL = sOrganizationName
        //                        // =====================================

        //                        sOrganizationName =
        //                            dr["sName"] != DBNull.Value
        //                                ? dr["sName"].ToString()!
        //                                : string.Empty,


        //                        // =====================================
        //                        // EMAIL
        //                        // DATABASE = sEmail
        //                        // MODEL = sOrganizationEmail
        //                        // =====================================

        //                        sOrganizationEmail =
        //                            dr["sEmail"] != DBNull.Value
        //                                ? dr["sEmail"].ToString()!
        //                                : string.Empty,


        //                        // =====================================
        //                        // MOBILE
        //                        // =====================================

        //                        sMobile =
        //                            dr["sMobile"] != DBNull.Value
        //                                ? dr["sMobile"].ToString()!
        //                                : string.Empty,


        //                        // =====================================
        //                        // DESIGNATION
        //                        // =====================================

        //                        sDesignation =
        //                            dr["sDesignation"] != DBNull.Value
        //                                ? dr["sDesignation"].ToString()!
        //                                : string.Empty,


        //                        // =====================================
        //                        // DATE OF BIRTH
        //                        // =====================================

        //                        dDateOfBirth =
        //                            dr["dDateOfBirth"] != DBNull.Value
        //                                ? Convert.ToDateTime(
        //                                    dr["dDateOfBirth"])
        //                                : null,


        //                        // =====================================
        //                        // COMPANY LOGO
        //                        // =====================================

        //                        sCompanyLogo =
        //                            dr["sCompanyLogo"] != DBNull.Value
        //                                ? dr["sCompanyLogo"].ToString()!
        //                                : string.Empty,


        //                        // =====================================
        //                        // COMPANY ADDRESS
        //                        // =====================================

        //                        sCompanyAddress =
        //                            dr["sCompanyAddress"] != DBNull.Value
        //                                ? dr["sCompanyAddress"].ToString()!
        //                                : string.Empty,


        //                        // =====================================
        //                        // ESTABLISHMENT YEAR
        //                        // =====================================

        //                        nEstablishmentYear =
        //                            dr["nEstablishmentYear"] != DBNull.Value
        //                                ? Convert.ToInt32(
        //                                    dr["nEstablishmentYear"])
        //                                : 0,


        //                        // =====================================
        //                        // GST NUMBER
        //                        // =====================================

        //                        sGSTNo =
        //                            dr["sGSTNo"] != DBNull.Value
        //                                ? dr["sGSTNo"].ToString()!
        //                                : string.Empty,


        //                        // =====================================
        //                        // CIN NUMBER
        //                        // =====================================

        //                        sCINNo =
        //                            dr["sCINNo"] != DBNull.Value
        //                                ? dr["sCINNo"].ToString()!
        //                                : string.Empty,


        //                        // =====================================
        //                        // EMPLOYEE STRENGTH
        //                        // =====================================

        //                        nEmployeeStrength =
        //                            dr["nEmployeeStrength"] != DBNull.Value
        //                                ? dr["nEmployeeStrength"].ToString()!
        //                                : string.Empty,


        //                        // =====================================
        //                        // CREATED DATE
        //                        // =====================================

        //                        dCreatedDate =
        //                            dr["dCreatedDate"] != DBNull.Value
        //                                ? Convert.ToDateTime(
        //                                    dr["dCreatedDate"])
        //                                : DateTime.MinValue,


        //                        // =====================================
        //                        // MODIFIED DATE
        //                        // =====================================

        //                        dModifiedDate =
        //                            dr["dModifiedDate"] != DBNull.Value
        //                                ? Convert.ToDateTime(
        //                                    dr["dModifiedDate"])
        //                                : null,


        //                        // =====================================
        //                        // BIT
        //                        // =====================================

        //                        nBit =
        //                            dr["nBit"] != DBNull.Value &&
        //                            Convert.ToBoolean(
        //                                dr["nBit"]),


        //                        // =====================================
        //                        // SA BIT
        //                        // =====================================

        //                        nSABit =
        //                            dr["nSABit"] != DBNull.Value
        //                                ? Convert.ToBoolean(
        //                                    dr["nSABit"])
        //                                : null
        //                    };
        //                }
        //            }
        //        }
        //    }


        //    // =====================================================
        //    // PROFILE NOT FOUND
        //    // =====================================================

        //    if (model == null)
        //        return NotFound();


        //    // =====================================================
        //    // SEND ORGANIZATION CODE
        //    // =====================================================

        //    ViewBag.OrgCode = id;


        //    // =====================================================
        //    // OPTIONAL SESSION VALUES
        //    // Same parameters as EditProfile
        //    // =====================================================

        //    ViewBag.OrgID = orgId;

        //    ViewBag.OrgName =
        //        model.sOrganizationName;

        //    ViewBag.OrgEmail =
        //        model.sOrganizationEmail;


        //    // =====================================================
        //    // RETURN VIEW
        //    // =====================================================

        //    return View(model);
        //}

        #region "Org dashboard Table inner data table matching on count"
        // =========================================================
        // TRAINEE LIST
        // =========================================================

        // =========================================================
        // APPLIED TRAINEES FOR ORGANIZATION POST
        // =========================================================

        ////[HttpGet]
        ////[Route("Organization/OrgPositionTR/{id?}", Name = "OrganizationTraineeList")]
        ////[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        ////public IActionResult OrgPositionTR(int id)
        [HttpGet]
        [Route("Organization/OrgPositionTR/{id:int}")]
        public IActionResult OrgPositionTR(int id)
        {
            // =====================================================
            // GET ORGANIZATION ID FROM SESSION
            // =====================================================

            int? orgId = HttpContext.Session.GetInt32("OrgID");

            if (orgId == null || orgId <= 0)
            {
                return RedirectToAction(
                    "OrganizationLogin",
                    "Account");
            }

            // =====================================================
            // POST ID
            // =====================================================

            int postId = id;

            if (postId <= 0)
            {
                return NotFound("Invalid Post ID.");
            }

            // =====================================================
            // GET ORGANIZATION DETAILS
            // =====================================================

            var organization =
                _repository.GetOrganizationRegistrationDetails(
                    orgId.Value);

            if (organization == null)
            {
                return NotFound(
                    "Organization registration not found.");
            }

            if (organization.Value.RegDate == null)
            {
                return BadRequest(
                    "Organization Registration Date is missing.");
            }

            // =====================================================
            // ORGANIZATION CODE
            // =====================================================

            string organizationCode =
                "OR" +
                organization.Value.RegDate.Value
                    .ToString("ddMMyy") +
                organization.Value.OrganizationID
                    .ToString("D2");

            // =====================================================
            // GET TRAINEES
            // =====================================================

            List<OrganizationTraineeListViewModel> trainees =
                new List<OrganizationTraineeListViewModel>();

            string connectionString =
                _configuration.GetConnectionString(
                    "DefaultConnection");

            using (SqlConnection con =
                   new SqlConnection(connectionString))
            {
                using (SqlCommand cmd =
                       new SqlCommand(
                           "SP_OrgELigiblePositionCanId",
                           con))
                {
                    cmd.CommandType =
                        CommandType.StoredProcedure;

                    cmd.Parameters.Add(
                        "@OrganizationID",
                        SqlDbType.Int).Value =
                            orgId.Value;

                    cmd.Parameters.Add(
                        "@Postid",
                        SqlDbType.Int).Value =
                            postId;

                    con.Open();

                    using (SqlDataReader dr =
                           cmd.ExecuteReader())
                    {
                        while (dr.Read())
                        {
                            OrganizationTraineeListViewModel trainee =
                                new OrganizationTraineeListViewModel();

                            trainee.CandidateID =
                                dr["CandidateID"] != DBNull.Value
                                ? Convert.ToInt32(dr["CandidateID"])
                                : 0;

                            string firstName =
                                dr["sFName"] != DBNull.Value
                                ? dr["sFName"].ToString()
                                : "";

                            string lastName =
                                dr["sLName"] != DBNull.Value
                                ? dr["sLName"].ToString()
                                : "";

                            trainee.CandidateName =
                                (firstName + " " + lastName).Trim();

                            trainee.Email =
                                dr["sEmail"] != DBNull.Value
                                ? dr["sEmail"].ToString()
                                : "";

                            trainee.Mobile =
                                dr["sMobile"] != DBNull.Value
                                ? dr["sMobile"].ToString()
                                : "";

                            trainee.ApplyDate =
                                dr["CApplyDate"] != DBNull.Value
                                ? Convert.ToDateTime(dr["CApplyDate"])
                                : null;

                            trainee.PostID =
                                dr["PostId"] != DBNull.Value
                                ? Convert.ToInt32(dr["PostId"])
                                : 0;

                            trainee.StartDate =
                                dr["dStartDate"] != DBNull.Value
                                ? Convert.ToDateTime(dr["dStartDate"])
                                : null;

                            trainee.Status =
                                dr["Status"] != DBNull.Value
                                ? dr["Status"].ToString()
                                : "-";

                            trainee.FinalStatus =
                                dr["FinalStatus"] != DBNull.Value
                                ? dr["FinalStatus"].ToString()
                                : "-";

                            trainee.Comment =
                                dr["Comment"] != DBNull.Value
                                ? dr["Comment"].ToString()
                                : "";

                            trainees.Add(trainee);
                        }
                    }
                }
            }

            // =====================================================
            // VIEW BAG
            // =====================================================

            ViewBag.OrgID = orgId.Value;
            ViewBag.OrgCode = organizationCode;
            ViewBag.OrgName =
                HttpContext.Session.GetString("OrgName");

            ViewBag.OrgEmail =
                HttpContext.Session.GetString("OrgEmail");

            ViewBag.PostID = postId;

            //return View("TraineeList", trainees);
            return View(trainees);
        }
        #endregion




        // khushi 08-10
        [HttpGet]
        public IActionResult Trainees()
        {
            List<TraineeProfileListM> trainees = new List<TraineeProfileListM>();

            string connectionString =
                _configuration.GetConnectionString("DefaultConnection");

            using (SqlConnection con = new SqlConnection(connectionString))
            {
                using (SqlCommand cmd = new SqlCommand(
                    "SP_GetOrganizationTraineeProfiles",
                    con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;

                    con.Open();

                    using (SqlDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            trainees.Add(new TraineeProfileListM
                            {
                                SrNo = reader["SrNo"] == DBNull.Value
                                    ? 0
                                    : Convert.ToInt32(reader["SrNo"]),

                                CandidateID = reader["CandidateID"] == DBNull.Value
                                    ? 0
                                    : Convert.ToInt32(reader["CandidateID"]),

                                CandidateName =
                                    reader["CandidateName"]?.ToString() ?? "",

                                Photo =
                                    reader["Photo"]?.ToString() ?? "",

                                TechnicalSkill =
                                    reader["TechnicalSkill"]?.ToString() ?? "",

                                NonTechnicalSkill =
                                    reader["NonTechnicalSkill"]?.ToString() ?? "",

                                MedicalSkill =
                                    reader["MedicalSkill"]?.ToString() ?? "",

                                Country =
                                    reader["Country"]?.ToString() ?? "",

                                State =
                                    reader["State"]?.ToString() ?? "",

                                City =
                                    reader["City"]?.ToString() ?? ""
                            });
                        }
                    }
                }
            }

            return View(trainees);
        }

        [HttpGet]
        [Route("Organization/ViewOrgProfile/{id?}")]
        public IActionResult ViewOrgProfile(string? id)
        {
            int? orgID = HttpContext.Session.GetInt32("OrgID");

            if (!orgID.HasValue)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }

            // Use the URL ID when provided; otherwise use the logged-in organization ID.
            string profileId = string.IsNullOrWhiteSpace(id)
                ? orgID.Value.ToString()
                : id;

            OrgProfile? model =
                _repository.GetOrganizationProfileByCode(profileId);

            if (model == null)
            {
                return NotFound("Organization profile not found.");
            }

            // Organization users can view only their own profile.
            //if (model.nOrgID != orgID.Value)
            //{
            //    return Forbid();
            //}

            ViewData["Title"] = "View Organization Profile";
            ViewData["Panel"] = "Organization";
            ViewData["UserName"] = model.sOrganizationName;

            return View("~/Views/Organization/ViewOrgProfile.cshtml", model);
        }

        // Shrirang 15/10/26
        // org question bank code 


        [HttpGet]
        public IActionResult UploadQuestionBank()
        {
            int? orgId = HttpContext.Session.GetInt32("OrgID");

            if (orgId == null || orgId <= 0)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }

            return View(new OrgQuestionBank());
        }

        

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadQuestionBank(
    OrgQuestionBank model,
    bool publish = false)
        {
            int? orgId = HttpContext.Session.GetInt32("OrgID");

            if (orgId == null || orgId <= 0)
                return RedirectToAction("OrganizationLogin", "Account");

            model.OrgID = orgId.Value;
            model.AudienceType = "AllCandidates";

            if (model.QuestionFile == null || model.QuestionFile.Length == 0)
            {
                ModelState.AddModelError(
                    nameof(model.QuestionFile),
                    "Please select a question paper file.");
            }
            else
            {
                string extension = Path.GetExtension(
                    model.QuestionFile.FileName).ToLowerInvariant();

                string[] allowedExtensions =
                {
            ".pdf", ".doc", ".docx", ".txt", ".xls", ".xlsx"
        };

                if (!allowedExtensions.Contains(extension))
                {
                    ModelState.AddModelError(
                        nameof(model.QuestionFile),
                        "Unsupported file type.");
                }

                if (model.QuestionFile.Length > 10 * 1024 * 1024)
                {
                    ModelState.AddModelError(
                        nameof(model.QuestionFile),
                        "Maximum file size is 10 MB.");
                }
            }

            if (!ModelState.IsValid)
                return View(model);

            string storagePath = _configuration["QuestionBankStoragePath"]
                ?? Path.Combine(
                    _environment.ContentRootPath,
                    "App_Data",
                    "QuestionBank");

            Directory.CreateDirectory(storagePath);

            string fileExtension = Path.GetExtension(
                model.QuestionFile!.FileName).ToLowerInvariant();

            string storedFileName =
                $"{Guid.NewGuid():N}{fileExtension}";

            string fullPath = Path.Combine(storagePath, storedFileName);

            try
            {
                await using (var stream = new FileStream(
                    fullPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    await model.QuestionFile.CopyToAsync(stream);
                }

                model.OriginalFileName =
                    Path.GetFileName(model.QuestionFile.FileName);

                model.StoredFileName = storedFileName;
                model.FileExtension = fileExtension;
                model.ContentType = model.QuestionFile.ContentType;
                model.FileSizeBytes = model.QuestionFile.Length;
                model.FilePath = fullPath;

                // IMPORTANT: Use the submitted button value.
                model.IsPublished = publish;

                model.IsDeleted = false;
                model.CreatedDate = DateTime.Now;

                int questionBankId =
                    await _questionBankRepository.InsertAsync(model);

                if (questionBankId <= 0)
                    throw new InvalidOperationException(
                        "Question bank was not saved.");

                TempData["SuccessMessage"] = publish
                    ? "Question bank uploaded and published successfully."
                    : "Question bank saved as draft successfully.";

                return RedirectToAction(nameof(ViewQuestionBank));
            }
            catch (Exception)
            {
                if (System.IO.File.Exists(fullPath))
                    System.IO.File.Delete(fullPath);

                ModelState.AddModelError(
                    string.Empty,
                    "Unable to save the question bank. Please try again.");

                return View(model);
            }
        }


        [HttpGet]
        public async Task<IActionResult> ViewQuestionBank(
            string? searchText,
            string? category,
            string? streamDomain,
            string? status)
        {
            int? orgId = HttpContext.Session.GetInt32("OrgID");

            if (orgId == null || orgId <= 0)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }

            var questionBanks =
                await _questionBankRepository.GetQuestionBanksAsync(
                    orgId.Value,
                    searchText,
                    category,
                    streamDomain,
                    status);

            ViewBag.SearchText = searchText;
            ViewBag.SelectedCategory = category;
            ViewBag.SelectedStreamDomain = streamDomain;
            ViewBag.SelectedStatus = status ?? "All";

            ViewBag.TotalCount = questionBanks.Count;
            ViewBag.PublishedCount = questionBanks.Count(q => q.IsPublished);
            ViewBag.DraftCount = questionBanks.Count(q => !q.IsPublished);

            return View(questionBanks);
        }


        [HttpGet]
        public async Task<IActionResult> ViewQuestionFile(int id)
        {
            int? orgId = HttpContext.Session.GetInt32("OrgID");

            if (orgId == null || orgId <= 0)
                return RedirectToAction("OrganizationLogin", "Account");

            var questionBank =
                await _questionBankRepository.GetQuestionBankByIdAsync(id, orgId.Value);

            if (questionBank == null)
                return NotFound("Question paper not found.");

            // Do not expose unpublished question papers through the view action.
            if (!questionBank.IsPublished)
                return NotFound("Published question paper not found.");

            if (!TryGetSafeQuestionFilePath(questionBank, out string fullPath))
                return NotFound("Question paper file not found.");

            string contentType = questionBank.FileExtension.ToLowerInvariant() switch
            {
                ".pdf" => "application/pdf",
                ".txt" => "text/plain",
                _ => "application/octet-stream"
            };

            Response.Headers["X-Content-Type-Options"] = "nosniff";

            // PDF and text can be displayed inline; other formats are downloaded.
            if (contentType == "application/octet-stream")
                return PhysicalFile(fullPath, contentType, questionBank.OriginalFileName);

            return PhysicalFile(fullPath, contentType);
        }

        [HttpGet]
        public async Task<IActionResult> DownloadQuestionFile(int id)
        {
            int? orgId = HttpContext.Session.GetInt32("OrgID");

            if (orgId == null || orgId <= 0)
                return RedirectToAction("OrganizationLogin", "Account");

            var questionBank =
                await _questionBankRepository.GetQuestionBankByIdAsync(id, orgId.Value);

            if (questionBank == null)
                return NotFound("Question paper not found.");

            if (!TryGetSafeQuestionFilePath(questionBank, out string fullPath))
                return NotFound("Question paper file not found.");

            Response.Headers["X-Content-Type-Options"] = "nosniff";

            return PhysicalFile(
                fullPath,
                "application/octet-stream",
                Path.GetFileName(questionBank.OriginalFileName));
        }

        private bool TryGetSafeQuestionFilePath(
            OrgQuestionBank questionBank,
            out string fullPath)
        {
            fullPath = string.Empty;

            string storagePath = _configuration["QuestionBankStoragePath"]
                ?? Path.Combine(_environment.ContentRootPath, "App_Data", "QuestionBank");

            string storageRoot = Path.GetFullPath(storagePath);
            string expectedFilePath = Path.GetFullPath(
                Path.Combine(storageRoot, questionBank.StoredFileName));

            // Files must be directly inside the configured storage folder.
            string? expectedDirectory = Path.GetDirectoryName(expectedFilePath);

            if (!string.Equals(
                expectedDirectory,
                storageRoot.TrimEnd(Path.DirectorySeparatorChar),
                OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase
                    : StringComparison.Ordinal))
            {
                return false;
            }

            // The stored path must match the generated stored filename.
            string databasePath = Path.GetFullPath(questionBank.FilePath);

            if (!string.Equals(
                databasePath,
                expectedFilePath,
                OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase
                    : StringComparison.Ordinal))
            {
                return false;
            }

            if (!System.IO.File.Exists(expectedFilePath))
                return false;

            fullPath = expectedFilePath;
            return true;
        }


        //public IActionResult CreateDrive(IFormCollection form)
        //{
        //    // Temporary test: verify that the form submits successfully.
        //    ViewBag.Message = "Recruitment drive form submitted successfully.";

        //    return View();
        //}
        public IActionResult OrgAlumni()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult OrgAlumni(IFormCollection form)
        {
            // Validate required fields on the server.
            string[] requiredFields =
            {
        "AlumniName",
        "GraduationYear",
        "Email",
        "Company",
        "Designation"
    };

            foreach (string field in requiredFields)
            {
                if (!form.ContainsKey(field) ||
                    string.IsNullOrWhiteSpace(form[field].ToString()))
                {
                    ViewBag.ErrorMessage =
                        $"Please provide the required field: {field}.";

                    return View();
                }
            }

            // Validate email format.
            string email = form["Email"].ToString();

            try
            {
                var address = new System.Net.Mail.MailAddress(email);

                if (address.Address != email.Trim())
                {
                    ViewBag.ErrorMessage = "Please enter a valid email address.";
                    return View();
                }
            }
            catch (FormatException)
            {
                ViewBag.ErrorMessage = "Please enter a valid email address.";
                return View();
            }

            // Temporary prototype: no database operation is performed.
            ViewBag.Message =
                "Alumni profile submitted successfully. Database saving is not configured yet.";

            return View();
        }


        //new 16-10

        public IActionResult PhasesIndex() => View();
        public IActionResult Drives() => View();
        public IActionResult Assessments() => View();
        public IActionResult QuestionBank() => View();
        public IActionResult Results() => View();
        public IActionResult InterviewSchedule() => View();
        public IActionResult InterviewPanels() => View();
        public IActionResult InterviewFeedback() => View();
        public IActionResult InterviewRounds() => View();
        public IActionResult Pipeline() => View();
        public IActionResult Offers() => View();
        public IActionResult Notifications() => View();


        public IActionResult GradeNormalization() => View();
        public IActionResult Sourcing() => View();
        public IActionResult DriveTracking() => View();
        public IActionResult SharedData() => View();
        public IActionResult History() => View();
        public IActionResult EditOrganizationRegistration() => View();
        public IActionResult CreateDrive() => View();



        [HttpGet]
        [ResponseCache(
            NoStore = true,
            Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> ActivityLog()
        {
            // 1. Verify organization login
            int? orgId = HttpContext.Session.GetInt32("OrgID");

            if (orgId == null)
            {
                return RedirectToAction("OrganizationLogin", "Account");
            }

            // 2. Prepare activity records
            var activities = new List<CandidateActivityLogViewModel>();

            string connectionString =
                _configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException(
                    "DefaultConnection is missing from configuration.");


            //    // 3. Fetch only the currently logged-in organization's records
            //    const string query = @"
            //SELECT
            //    VisitID,
            //    IPAddress,
            //    ISP,
            //    Country,
            //    Region,
            //    City,
            //    TimeZone,
            //    BrowserName,
            //    BrowserVersion,
            //    OperatingSystem,
            //    DeviceType,
            //    RequestPath,
            //    PageName,
            //    ReferrerUrl,
            //    VisitDateTime,
            //    IsLoggedIn
            //FROM dbo.tblLoginPageVisits
            //WHERE UserID = @OrgID
            //  AND UserType = @UserType
            //  AND PanelType = @PanelType
            //ORDER BY VisitDateTime DESC;";
            // 3. Fetch only the currently logged-in organization's records
            //anam Fetch only the currently logged-in organization's records
            const string query = @"
SELECT TOP (500)
    VisitID,
    IPAddress,
    ISP,
    Country,
    Region,
    City,
    TimeZone,
    BrowserName,
    BrowserVersion,
    OperatingSystem,
    DeviceType,
    RequestPath,
    PageName,
    ReferrerUrl,
    VisitDateTime,
    IsLoggedIn
FROM
(
    -- New tracking records
    SELECT
        VisitID,
        IPAddress,
        ISP,
        Country,
        Region,
        City,
        TimeZone,
        BrowserName,
        BrowserVersion,
        OperatingSystem,
        DeviceType,
        RequestPath,
        PageName,
        ReferrerUrl,
        VisitDateTime,
        IsLoggedIn
    FROM dbo.tblLoginPageVisits
    WHERE UserID = @OrgID
      AND UserType = @UserType
      AND PanelType = @PanelType

    UNION ALL

    -- Older organization activity records
    SELECT
        ActivityLogID AS VisitID,
        IPAddress,
        CAST(NULL AS NVARCHAR(200)) AS ISP,
        CAST(NULL AS NVARCHAR(100)) AS Country,
        CAST(NULL AS NVARCHAR(100)) AS Region,
        CAST(NULL AS NVARCHAR(100)) AS City,
        CAST(NULL AS NVARCHAR(100)) AS TimeZone,
        AccessType AS BrowserName,
        CAST(NULL AS NVARCHAR(50)) AS BrowserVersion,
        CAST(NULL AS NVARCHAR(100)) AS OperatingSystem,
        CAST(NULL AS NVARCHAR(30)) AS DeviceType,
        CAST(NULL AS NVARCHAR(300)) AS RequestPath,
        CAST('OrganizationLogin' AS NVARCHAR(100)) AS PageName,
        CAST(NULL AS NVARCHAR(500)) AS ReferrerUrl,
        DateTime AS VisitDateTime,
        CAST(1 AS BIT) AS IsLoggedIn
    FROM dbo.tblOrganizationActivityLog
    WHERE OrgID = @OrgID
) AS CombinedActivities
ORDER BY VisitDateTime DESC;";
            //anam end Fetch only the currently logged-in organization's records

            await using var connection =
                new SqlConnection(connectionString);

            await using var command =
                new SqlCommand(query, connection);

            command.Parameters.Add("@OrgID", SqlDbType.Int)
                .Value = orgId.Value;

            command.Parameters.Add("@UserType", SqlDbType.NVarChar, 30)
                .Value = "Organization";

            command.Parameters.Add("@PanelType", SqlDbType.NVarChar, 30)
                .Value = "Organization";

            await connection.OpenAsync();

            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    activities.Add(new CandidateActivityLogViewModel
                    {
                        VisitID = Convert.ToInt64(reader["VisitID"]),
                        IPAddress = reader["IPAddress"] as string,
                        ISP = reader["ISP"] as string,
                        Country = reader["Country"] as string,
                        Region = reader["Region"] as string,
                        City = reader["City"] as string,
                        TimeZone = reader["TimeZone"] as string,
                        BrowserName = reader["BrowserName"] as string,
                        BrowserVersion = reader["BrowserVersion"] as string,
                        OperatingSystem = reader["OperatingSystem"] as string,
                        DeviceType = reader["DeviceType"] as string,
                        RequestPath = reader["RequestPath"] as string,
                        PageName = reader["PageName"] as string,
                        ReferrerUrl = reader["ReferrerUrl"] as string,
                        VisitDateTime = Convert.ToDateTime(
                            reader["VisitDateTime"]),
                        IsLoggedIn = Convert.ToBoolean(
                            reader["IsLoggedIn"])
                    });
                }
            }

            // 4. Return the organization activity view
            return View("ActivityLog", activities);
        }



    }
}
