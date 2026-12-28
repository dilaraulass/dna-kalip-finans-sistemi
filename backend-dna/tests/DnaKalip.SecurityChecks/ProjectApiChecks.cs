using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DnaKalip.Api.Data;
using DnaKalip.Api.Entities;
using Microsoft.EntityFrameworkCore;

internal static class ProjectApiChecks
{
    internal static async Task VerifyAsync(DnaKalipDbContext db, HttpClient admin, HttpClient accounting,
        HttpClient anonymous, Func<HttpClient, Task<string>> csrf, Action<bool, string> check)
    {
        const string root = "/api/projects";
        using var unauthorized = await anonymous.GetAsync(root + "/types");
        check(unauthorized.StatusCode == HttpStatusCode.Unauthorized, "Project endpoints require authentication");
        using var forbidden = await accounting.GetAsync(root + "/work-order-suggestion");
        check(forbidden.StatusCode == HttpStatusCode.Forbidden, "Existing accounting role does not gain project access");

        var customer = new Company { Name = "Project API test company" };
        db.Companies.Add(customer);
        db.Contracts.Add(new Contract { ContractNumber = "PROJECT-LEGACY-TEST", FinanceTab = "musteri", WorkOrderNumber = "26030" });
        await db.SaveChangesAsync();
        var token = await csrf(admin);
        async Task<(int Status, JsonNode? Body)> SendAsync(HttpMethod method, string path, object? body = null, bool withCsrf = true)
        {
            using var request = new HttpRequestMessage(method, path);
            if (withCsrf && method != HttpMethod.Get) request.Headers.Add("X-CSRF-TOKEN", token);
            if (body is not null) request.Content = JsonContent.Create(body);
            using var response = await admin.SendAsync(request);
            var json = await response.Content.ReadAsStringAsync();
            return ((int)response.StatusCode, json.Length > 0 ? JsonNode.Parse(json) : null);
        }

        var suggestion = await SendAsync(HttpMethod.Get, root + "/work-order-suggestion");
        var number = suggestion.Body?["workOrderNumber"]?.GetValue<string>();
        check(suggestion.Status == 200 && number == "26031", "Suggestion follows numeric legacy work orders");
        var payload = new { customerId = customer.Id, projectTypeId = 1, workOrderNumber = number };
        check((await SendAsync(HttpMethod.Post, root, payload, withCsrf: false)).Status == 403, "Project creation requires CSRF");
        check((await SendAsync(HttpMethod.Post, root, new { customerId = Guid.NewGuid(), projectTypeId = 1 })).Status == 400,
            "Project creation rejects unknown customer");

        var responses = await Task.WhenAll(SendAsync(HttpMethod.Post, root, payload), SendAsync(HttpMethod.Post, root, payload));
        check(responses.Count(r => r.Status == 201) == 1 && responses.Count(r => r.Status == 409) == 1,
            "Parallel project creation accepts exactly one request for the same work order");
        var conflict = responses.Single(r => r.Status == 409).Body!;
        check(conflict["code"]?.GetValue<string>() == "work_order_conflict" &&
            conflict["suggestedWorkOrderNumber"]?.GetValue<string>() == "26032", "Work order conflict provides next suggestion");
        var created = responses.Single(r => r.Status == 201).Body!;
        var id = created["id"]!.GetValue<string>();
        var originalVersion = created["version"]!.GetValue<string>();
        check((await SendAsync(HttpMethod.Post, root, new { customerId = customer.Id, projectTypeId = 1 }))
            is (201, var generated) && generated?["workOrderNumber"]?.GetValue<string>() == "26032",
            "Server assigns next work order when omitted");
        check((await SendAsync(HttpMethod.Get, root + "/" + id)).Status == 200, "Created project can be read");
        check((await SendAsync(HttpMethod.Put, root + "/" + id, payload)).Status == 400, "Project edit requires row version");
        check((await SendAsync(HttpMethod.Put, root + "/" + id,
            new { customerId = customer.Id, projectTypeId = 1, workOrderNumber = "26032", version = originalVersion })).Status == 409,
            "Editing cannot take another project work order");
        var updated = await SendAsync(HttpMethod.Put, root + "/" + id,
            new { customerId = customer.Id, projectTypeId = 1, workOrderNumber = " PRJ-26031 ", version = originalVersion });
        check(updated.Status == 200 && updated.Body?["workOrderNumber"]?.GetValue<string>() == "PRJ-26031" &&
            updated.Body?["version"]?.GetValue<string>() != originalVersion, "Project edit normalizes number and returns new version");
        var listing = await SendAsync(HttpMethod.Get, root + "?page=0&search=PRJ-26031");
        check(listing.Status == 200 && listing.Body?["totalCount"]?.GetValue<int>() == 1 &&
            listing.Body?["items"]?[0]?["customerName"]?.GetValue<string>() == customer.Name &&
            listing.Body?["items"]?[0]?["projectTypeName"]?.GetValue<string>() == "OFF-TOOL",
            "Project list supports search and returns customer and project type names");
        check((await SendAsync(HttpMethod.Get, root + "?page=-1")).Status == 400, "Project list validates pagination");
        var stale = await SendAsync(HttpMethod.Put, root + "/" + id,
            new { customerId = customer.Id, projectTypeId = 1, workOrderNumber = number, version = originalVersion });
        check(stale.Status == 409 && stale.Body?["code"]?.GetValue<string>() == "project_version_conflict",
            "Stale project edit is rejected");
        var target = Guid.Parse(id);
        check(await db.AccessAudits.CountAsync(a => a.TargetId == target && a.Action.StartsWith("project.")) == 2,
            "Only successful project writes are audited");

        var path = root + "/" + id;
        var moldBody = JsonSerializerBody(new
        {
            customerId = customer.Id, projectTypeId = 1, workOrderNumber = "PRJ-26031",
            version = updated.Body!["version"]!.GetValue<string>(),
            molds = new[]
            {
                new { number = 1, operations = new[] { new { number = 10, operationTypeId = 1 } },
                    suppliers = new[] { new { isInHouse = true, companyId = (Guid?)null } } },
                new { number = 2, operations = new[] { new { number = 10, operationTypeId = 4 } },
                    suppliers = new[] { new { isInHouse = false, companyId = (Guid?)customer.Id } } },
            },
        });
        var withMolds = await SendAsync(HttpMethod.Put, path, moldBody);
        check(withMolds.Status == 200, "Existing project accepts new molds with independent assignments");
        var detail = (await SendAsync(HttpMethod.Get, path)).Body!;
        check(detail["molds"]?[0]?["operations"]?[0]?["operationTypeId"]?.GetValue<int>() == 1 &&
            detail["molds"]?[1]?["operations"]?[0]?["operationTypeId"]?.GetValue<int>() == 4 &&
            detail["molds"]?[0]?["suppliers"]?[0]?["isInHouse"]?.GetValue<bool>() == true &&
            detail["molds"]?[1]?["suppliers"]?[0]?["companyId"]?.GetValue<Guid>() == customer.Id,
            "Mold operations and suppliers reload independently");
        check((await SendAsync(HttpMethod.Put, path, moldBody)).Status == 409, "Stale mold edits cannot overwrite saved data");
        moldBody["version"] = detail["version"]!.GetValue<string>();
        var operations = moldBody["molds"]![0]!["operations"]!.AsArray();
        operations.Add(operations[0]!.DeepClone());
        check((await SendAsync(HttpMethod.Put, path, moldBody)).Status == 400, "Duplicate operation numbers within a mold are rejected");
        operations.RemoveAt(1);
        var suppliers = moldBody["molds"]![0]!["suppliers"]!.AsArray();
        suppliers.Add(suppliers[0]!.DeepClone());
        check((await SendAsync(HttpMethod.Put, path, moldBody)).Status == 400, "Duplicate supplier assignments within a mold are rejected");
        suppliers.RemoveAt(1);
        var firstMoldId = await db.ProjectMolds.Where(m => m.ProjectId == target && m.Number == 1).Select(m => m.Id).SingleAsync();
        moldBody["molds"]!.AsArray().RemoveAt(1);
        operations[0]!["operationTypeId"] = 3;
        operations.Add(JsonSerializerBody(new { number = 20, operationTypeId = 2 }));
        suppliers.Clear();
        suppliers.Add(JsonSerializerBody(new { isInHouse = false, companyId = customer.Id }));
        var edited = await SendAsync(HttpMethod.Put, path, moldBody);
        check(edited.Status == 200, "Mold, operations and supplier edits save together");
        check(await db.ProjectMolds.CountAsync(m => m.ProjectId == target) == 1 &&
            await db.ProjectMoldOperations.CountAsync(o => o.ProjectMoldId == firstMoldId) == 2 &&
            await db.ProjectMoldSuppliers.AnyAsync(s => s.ProjectMoldId == firstMoldId && s.CompanyId == customer.Id),
            "Editing preserves the existing mold identity and removes the other mold");
        var headerOnly = (JsonObject)moldBody.DeepClone();
        headerOnly.Remove("molds");
        headerOnly["version"] = edited.Body!["version"]!.GetValue<string>();
        check((await SendAsync(HttpMethod.Put, path, headerOnly)).Status == 200 &&
            await db.ProjectMolds.AnyAsync(m => m.Id == firstMoldId), "Header-only update preserves mold records");

        moldBody.Remove("version");
        moldBody["workOrderNumber"] = "PRJ-MOLD-CREATE";
        check((await SendAsync(HttpMethod.Post, root, moldBody)).Status == 201, "New project can save molds in its first transaction");

        var contractBody = JsonSerializerBody(new
        {
            contractNumber = "PROJECT-LINK-TEST", financeTab = "musteri", companyId = customer.Id,
            projectId = target, workOrderNumber = "WRONG", currency = "EUR", totalAmount = 100,
            saveAsDraft = true, formDataJson = "{\"workOrderNumber\":\"WRONG\"}",
        });
        var linkedContract = await SendAsync(HttpMethod.Post, "/api/contracts", contractBody);
        check(linkedContract.Status == 201, "Contract can be linked to a selected project");
        var contractId = linkedContract.Body!["id"]!.GetValue<Guid>();
        var contractPath = "/api/contracts/" + contractId;
        var contractDetail = (await SendAsync(HttpMethod.Get, contractPath)).Body!;
        check(contractDetail["projectId"]!.GetValue<Guid>() == target &&
            contractDetail["workOrderNumber"]!.GetValue<string>() == "PRJ-26031" &&
            JsonNode.Parse(contractDetail["formDataJson"]!.GetValue<string>())?["workOrderNumber"]?.GetValue<string>() == "PRJ-26031",
            "Contract fields and printable form use the server work order");
        contractBody.Remove("projectId");
        contractBody["version"] = contractDetail["version"]!.GetValue<string>();
        check((await SendAsync(HttpMethod.Put, contractPath, contractBody)).Status == 200 &&
            await db.Contracts.AnyAsync(c => c.Id == contractId && c.ProjectId == target && c.WorkOrderNumber == "PRJ-26031"),
            "A contract update without project fields preserves the link and snapshot");

        var invoiceBody = JsonSerializerBody(new
        {
            companyId = customer.Id, projectId = Guid.NewGuid(), workOrderNumber = "MANUAL",
            expenseTypeId = 1, description = "Project link test", currency = "TRY", amount = 10,
            invoiceDate = "2026-12-01", dueDays = 30, status = "pending", invoiceIssued = false,
        });
        check((await SendAsync(HttpMethod.Post, "/api/expense-invoices", invoiceBody)).Status == 400,
            "Unknown project rejected for expense invoice");
        invoiceBody["projectId"] = target;
        var linkedInvoice = await SendAsync(HttpMethod.Post, "/api/expense-invoices", invoiceBody);
        check(linkedInvoice.Status == 201, "Expense invoice can be linked to a selected project");
        var invoiceId = linkedInvoice.Body!["id"]!.GetValue<Guid>();
        check(await db.ExpenseInvoices.AnyAsync(i => i.Id == invoiceId && i.ProjectId == target && i.WorkOrderNumber == "PRJ-26031"),
            "Invoice uses the server work order rather than the submitted text");
        invoiceBody.Remove("projectId");
        var invoicePath = "/api/expense-invoices/" + invoiceId;
        check((await SendAsync(HttpMethod.Put, invoicePath, invoiceBody)).Status == 204 &&
            await db.ExpenseInvoices.AnyAsync(i => i.Id == invoiceId && i.ProjectId == target && i.WorkOrderNumber == "PRJ-26031"),
            "Invoice updates without project fields preserve the link");
        invoiceBody["clearProject"] = true;
        check((await SendAsync(HttpMethod.Put, invoicePath, invoiceBody)).Status == 204 &&
            await db.ExpenseInvoices.AnyAsync(i => i.Id == invoiceId && i.ProjectId == null && i.WorkOrderNumber == "MANUAL"),
            "Explicit removal restores manual work order entry");
        check(await db.Contracts.AnyAsync(c => c.ContractNumber == "PROJECT-LEGACY-TEST" &&
            c.ProjectId == null && c.WorkOrderNumber == "26030"), "Legacy contract remains unchanged");

        await ProjectFinanceChecks.VerifyAsync(db, admin, accounting, target, customer.Id, token, check);

        var contractListPath = path + "/contracts";
        var approverId = await db.AppUsers.Where(u => u.Email == "approver@test.local").Select(u => u.Id).SingleAsync();
        db.UserPermissions.Add(new UserPermission { UserId = approverId, Code = "projects.view", Allowed = true });
        db.Contracts.Add(new Contract
        {
            ContractNumber = "PROJECT-ASSIGNED-TEST", FinanceTab = "tedarikci", ProjectId = target,
            ContractDate = new DateOnly(2026, 12, 11), WorkflowStatus = "pending", AssignedToUserId = approverId,
        });
        await db.SaveChangesAsync();
        var contractList = await SendAsync(HttpMethod.Get, contractListPath);
        var related = contractList.Body!.AsArray();
        check(contractList.Status == 200 && related.Any(c =>
            c?["contractNumber"]?.GetValue<string>() == "FIN-CUSTOMER" &&
            c["financeTab"]?.GetValue<string>() == "musteri" &&
            c["contractDate"]?.GetValue<string>() == "2026-12-10" &&
            c["workflowStatus"]?.GetValue<string>() == "active") && related.Any(c =>
            c?["contractNumber"]?.GetValue<string>() == "PROJECT-ASSIGNED-TEST" &&
            c["financeTab"]?.GetValue<string>() == "tedarikci" &&
            c["workflowStatus"]?.GetValue<string>() == "pending"), "Project shows linked customer and supplier contract metadata");
        check(related.Count == 3 &&
            related.All(c => (c as JsonObject)!.Count == 9) &&
            related.Any(c => c?["contractNumber"]?.GetValue<string>() == "PROJECT-LINK-TEST" &&
                c["workflowStatus"]?.GetValue<string>() == "draft"),
            "Project contract list excludes archived and unrelated records and returns only summary metadata");
        using (var viewerResult = await accounting.GetAsync(contractListPath))
        {
            var visible = JsonNode.Parse(await viewerResult.Content.ReadAsStringAsync())!.AsArray();
            check(viewerResult.StatusCode == HttpStatusCode.OK && visible.Count == 2 &&
                visible.All(c => c?["workflowStatus"]?.GetValue<string>() != "draft"),
                "Project scope keeps other users' drafts hidden and shows assigned contracts");
        }
        db.UserPermissions.Add(new UserPermission { UserId = approverId, Code = "contracts.view", Allowed = false });
        await db.SaveChangesAsync();
        using (var noContractAccess = await accounting.GetAsync(contractListPath))
            check(noContractAccess.StatusCode == HttpStatusCode.Forbidden, "Project access alone does not grant contract visibility");
        check((await SendAsync(HttpMethod.Get, $"/api/projects/{Guid.NewGuid()}/contracts")).Status == 404,
            "Contract summary returns not found for an unknown project");

        const string png = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/l6sAAAAASUVORK5CYII=";
        const string webp = "data:image/webp;base64,UklGRiIAAABXRUJQVlA4IBYAAAAwAQCdASoBAAEAAUAmJaQAA3AA/v89WAAAAA==";
        var referenceBody = (JsonObject)headerOnly.DeepClone();
        referenceBody["version"] = (await SendAsync(HttpMethod.Get, path)).Body!["version"]!.GetValue<string>();
        referenceBody["references"] = new JsonArray(
            JsonSerializerBody(new { referenceNumber = " REF-A ", image = png }),
            JsonSerializerBody(new { referenceNumber = "REF-B", image = webp }));
        var savedRefs = await SendAsync(HttpMethod.Put, path, referenceBody);
        check(savedRefs.Status == 200, "Two reference images save on the same project");
        var readRefs = (await SendAsync(HttpMethod.Get, path)).Body!;
        check(readRefs["references"]?[0]?["referenceNumber"]?.GetValue<string>() == "REF-A" &&
            readRefs["references"]?[0]?["image"]?.GetValue<string>() == png &&
            readRefs["references"]?[1]?["image"]?.GetValue<string>() == webp, "Separate reference images reload intact");
        check((await SendAsync(HttpMethod.Put, path, referenceBody)).Status == 409, "Stale reference edit cannot overwrite images");
        referenceBody["version"] = readRefs["version"]!.GetValue<string>();
        referenceBody["references"]![1]!["referenceNumber"] = "ref-a";
        check((await SendAsync(HttpMethod.Put, path, referenceBody)).Status == 400, "Duplicate reference numbers are rejected");
        referenceBody["references"]![1]!["referenceNumber"] = "REF-B";
        referenceBody["references"]![1]!["image"] = "data:image/png;base64,SGVsbG8=";
        check((await SendAsync(HttpMethod.Put, path, referenceBody)).Status == 400, "Non-image bytes are rejected");
        referenceBody["references"]![1]!["image"] = null;
        var removedImage = await SendAsync(HttpMethod.Put, path, referenceBody);
        check(removedImage.Status == 200 && removedImage.Body?["references"]?[0]?["image"]?.GetValue<string>() == png &&
            removedImage.Body?["references"]?[1]?["image"] is null, "Removing one reference image leaves the other intact");
        referenceBody["version"] = removedImage.Body!["version"]!.GetValue<string>();
        referenceBody.Remove("references");
        var preserved = await SendAsync(HttpMethod.Put, path, referenceBody);
        check(preserved.Status == 200 && preserved.Body?["references"]?[0]?["image"]?.GetValue<string>() == png,
            "Project updates without reference fields preserve saved images");
        referenceBody.Remove("version");
        referenceBody["workOrderNumber"] = "REF-CREATE-TEST";
        referenceBody["references"] = new JsonArray(JsonSerializerBody(new { referenceNumber = "NEW-REF", image = png }));
        var createdWithRef = await SendAsync(HttpMethod.Post, root, referenceBody);
        check(createdWithRef.Status == 201 && createdWithRef.Body?["references"]?[0]?["image"]?.GetValue<string>() == png,
            "New project can save a reference image in its first transaction");

        var completion = (JsonObject)referenceBody.DeepClone();
        completion.Remove("references");
        var completionPath = root + "/" + createdWithRef.Body!["id"]!.GetValue<string>();
        completion["version"] = createdWithRef.Body["version"]!.GetValue<string>();
        completion["isCompleted"] = true;
        var noDate = await SendAsync(HttpMethod.Put, completionPath, completion);
        check(noDate.Status == 400 && noDate.Body?["errors"]?["completedOn"] is not null,
            "Marking a project completed requires a date");
        completion["completedOn"] = "2026-12-15";
        var completed = await SendAsync(HttpMethod.Put, completionPath, completion);
        check(completed.Status == 200 && completed.Body?["completedOn"]?.GetValue<string>() == "2026-12-15",
            "Project completion and date are saved together");
        var completedList = await SendAsync(HttpMethod.Get, root + "?search=REF-CREATE-TEST");
        check(completedList.Status == 200 && completedList.Body?["items"]?[0]?["completedOn"]?.GetValue<string>() == "2026-12-15",
            "Completed project date is exposed in the list");
        completion["isCompleted"] = false;
        completion.Remove("completedOn");
        check((await SendAsync(HttpMethod.Put, completionPath, completion)).Status == 409,
            "A stale form cannot reopen a completed project");
        completion["version"] = completed.Body!["version"]!.GetValue<string>();
        completion.Remove("isCompleted");
        var preservedCompletion = await SendAsync(HttpMethod.Put, completionPath, completion);
        check(preservedCompletion.Status == 200 && preservedCompletion.Body?["completedOn"]?.GetValue<string>() == "2026-12-15",
            "Older clients preserve the completion date");
        completion["version"] = preservedCompletion.Body!["version"]!.GetValue<string>();
        completion["isCompleted"] = false;
        var reopened = await SendAsync(HttpMethod.Put, completionPath, completion);
        check(reopened.Status == 200 && reopened.Body?["completedOn"] is null, "Reopening clears the completion date");

        var rfqProject = await db.Projects.SingleAsync(p => p.Id == target);
        rfqProject.RfqNumber = "RFQ-SUGGEST-90";
        rfqProject.ProjectCode = "H84X";
        rfqProject.PlannedEndDate = new DateOnly(2027, 2, 20);
        rfqProject.ActualStartDate = new DateOnly(2027, 1, 1);
        var draftContract = await db.Contracts.SingleAsync(c => c.Id == contractId);
        draftContract.ProjectNumber = "FROM-CONTRACT";
        draftContract.ReferenceNumber = "REF-FROM-CONTRACT";
        draftContract.MoldCount = 3;
        draftContract.ContractType = "MP0";
        draftContract.FormDataJson = JsonSerializerBody(new { partImage = png, secret = "NOT-RETURNED", totalAmount = 12345 }).ToJsonString();
        await db.SaveChangesAsync();
        var rfqPath = root + "/suggestions/rfq?search=RFQ-SUGGEST-90";
        var rfq = await SendAsync(HttpMethod.Get, rfqPath + "&customerId=" + customer.Id);
        check(rfq.Status == 200 && rfq.Body?[0]?["projectCode"]?.GetValue<string>() == "H84X" &&
            rfq.Body?[0]?["plannedEndDate"]?.GetValue<string>() == "2027-02-20" &&
            !(rfq.Body![0] as JsonObject)!.ContainsKey("actualStartDate"), "RFQ suggestions provide planned fields but do not reuse actual dates");
        check((await SendAsync(HttpMethod.Get, rfqPath + "&excludeId=" + target)).Body?.AsArray().Count == 0 &&
            (await SendAsync(HttpMethod.Get, rfqPath + "&customerId=" + Guid.NewGuid())).Body?.AsArray().Count == 0,
            "RFQ suggestions honor customer and current project exclusion");
        var contractSourcePath = root + "/suggestions/customer-contracts";
        var choices = await SendAsync(HttpMethod.Get, contractSourcePath + "?search=PROJECT-LINK-TEST");
        check(choices.Status == 200 && choices.Body?.AsArray().Count == 1 &&
            choices.Body?[0]?["id"]?.GetValue<Guid>() == contractId, "Customer contract search identifies the linked source");
        var imported = await SendAsync(HttpMethod.Get, contractSourcePath + "/" + contractId);
        check(imported.Status == 200 && imported.Body?["projectCode"]?.GetValue<string>() == "FROM-CONTRACT" &&
            imported.Body?["referenceImage"]?.GetValue<string>() == png &&
            imported.Body?["moldCount"]?.GetValue<int>() == 3 && imported.Body?["projectTypeId"]?.GetValue<int>() == 2 &&
            !imported.Body!.ToJsonString().Contains("NOT-RETURNED"), "Customer contract exposes only allowed project suggestion data");
        check((await SendAsync(HttpMethod.Get, contractSourcePath + "?search=FIN-ARCHIVED")).Body?.AsArray().Count == 0 &&
            (await SendAsync(HttpMethod.Get, contractSourcePath + "?search=PROJECT-ASSIGNED-TEST")).Body?.AsArray().Count == 0,
            "Archived and supplier contracts are not suggested");
        db.UserPermissions.Add(new UserPermission { UserId = approverId, Code = "projects.edit", Allowed = true });
        var contractGrant = await db.UserPermissions.SingleAsync(p => p.UserId == approverId && p.Code == "contracts.view");
        contractGrant.Allowed = true;
        await db.SaveChangesAsync();
        using (var hidden = await accounting.GetAsync(contractSourcePath + "/" + contractId))
            check(hidden.StatusCode == HttpStatusCode.NotFound, "Customer contract suggestions do not reveal other users' drafts");
        contractGrant.Allowed = false;
        await db.SaveChangesAsync();
        using (var forbiddenSuggestion = await accounting.GetAsync(contractSourcePath + "/" + contractId))
            check(forbiddenSuggestion.StatusCode == HttpStatusCode.Forbidden, "Project edit alone does not grant customer contract access");
        check(await db.Projects.CountAsync(p => p.ProjectCode == "FROM-CONTRACT") == 0,
            "Suggestions do not write project data");

        var moldA = new ProjectMold { ProjectId = target, Number = 81, Suppliers = [new() { CompanyId = customer.Id }] };
        var moldB = new ProjectMold { ProjectId = target, Number = 82, Suppliers = [new() { CompanyId = customer.Id }] };
        var otherMold = new ProjectMold { ProjectId = createdWithRef.Body!["id"]!.GetValue<Guid>(), Number = 1,
            Suppliers = [new() { CompanyId = customer.Id }] };
        db.ProjectMolds.AddRange(moldA, moldB, otherMold);
        await db.SaveChangesAsync();
        var assignmentA = moldA.Suppliers.Single().Id;
        var assignmentB = moldB.Suppliers.Single().Id;
        var options = await SendAsync(HttpMethod.Get, path + "/contract-mold-options?companyId=" + customer.Id);
        check(options.Status == 200 && options.Body!.AsArray().Any(row => row?["id"]?.GetValue<Guid>() == assignmentA) &&
            options.Body.AsArray().All(row => row?["id"]?.GetValue<Guid>() != otherMold.Suppliers.Single().Id),
            "Contract mold options are scoped to project and supplier");
        var coverage = JsonSerializerBody(new
        {
            contractNumber = "PROJECT-MOLD-COVERAGE", financeTab = "tedarikci", companyId = customer.Id,
            projectId = target, currency = "EUR", totalAmount = 100, saveAsDraft = true,
            moldSupplierIds = new[] { otherMold.Suppliers.Single().Id },
        });
        check((await SendAsync(HttpMethod.Post, "/api/contracts", coverage)).Status == 400,
            "Supplier contracts cannot cover molds from another project");
        coverage["moldSupplierIds"] = JsonSerializerBody(new { ids = new[] { assignmentA, assignmentB } })["ids"]!.DeepClone();
        var covered = await SendAsync(HttpMethod.Post, "/api/contracts", coverage);
        check(covered.Status == 201 && covered.Body?["moldSupplierIds"]?.AsArray().Count == 2, "Supplier contract can cover two molds");
        var listedCoverage = (await SendAsync(HttpMethod.Get, contractListPath)).Body!.AsArray()
            .Single(row => row?["contractNumber"]?.GetValue<string>() == "PROJECT-MOLD-COVERAGE");
        check(listedCoverage!["moldNumbers"]!.AsArray().Select(n => n!.GetValue<int>()).SequenceEqual([81, 82]),
            "Project lists the exact mold numbers covered by the supplier contract");
        var removing = (JsonObject)headerOnly.DeepClone();
        removing["version"] = (await SendAsync(HttpMethod.Get, path)).Body!["version"]!.GetValue<string>();
        removing["molds"] = new JsonArray();
        check((await SendAsync(HttpMethod.Put, path, removing)).Status == 409 &&
            await db.ProjectMolds.AnyAsync(m => m.Id == moldA.Id), "Project edit cannot silently delete covered molds");
        var coveredPath = "/api/contracts/" + covered.Body!["id"]!.GetValue<string>();
        coverage["version"] = covered.Body["version"]!.GetValue<string>();
        coverage.Remove("moldSupplierIds");
        var oldClient = await SendAsync(HttpMethod.Put, coveredPath, coverage);
        check(oldClient.Status == 200 && oldClient.Body?["moldSupplierIds"]?.AsArray().Count == 2,
            "Old contract clients preserve mold coverage");
        coverage["version"] = oldClient.Body!["version"]!.GetValue<string>();
        coverage["moldSupplierIds"] = new JsonArray();
        var clearedCoverage = await SendAsync(HttpMethod.Put, coveredPath, coverage);
        check(clearedCoverage.Status == 200 && clearedCoverage.Body?["moldSupplierIds"]?.AsArray().Count == 0,
            "Supplier contract can explicitly remove coverage");

        var type = await SendAsync(HttpMethod.Post, root + "/types", new { name = "Deneme Sözleşme Türü" });
        check(type.Status == 201 && (await SendAsync(HttpMethod.Post, root + "/types",
            new { name = "Deneme Sözleşme Türü" })).Status == 409, "Project type catalog persists values and prevents duplicates");
        var datesPath = path + "/dates";
        var dated = (await SendAsync(HttpMethod.Get, path)).Body!;
        var quickDate = new { version = dated["version"]!.GetValue<string>(), plannedEndDate = "2027-05-01" };
        check((await SendAsync(HttpMethod.Patch, datesPath, quickDate)).Status == 204 &&
            (await SendAsync(HttpMethod.Patch, datesPath, quickDate)).Status == 409,
            "Quick dates are persisted and stale writes are refused");
        check((await SendAsync(HttpMethod.Get, path + "/start-date-suggestion")).Body?["contractNumber"]?.GetValue<string>() == "FIN-CUSTOMER",
            "Start date is suggested from an active customer contract");

        var financePath = path + "/finance-summary";
        var beforeOverride = (await SendAsync(HttpMethod.Get, financePath)).Body!;
        var overridePath = path + "/finance-override/customer";
        var manual = new { amountTry = 5000, reason = "Onaylı bütçe", version = beforeOverride["version"]!.GetValue<string>() };
        check((await SendAsync(HttpMethod.Put, overridePath, manual)).Status == 204 &&
            (await SendAsync(HttpMethod.Put, overridePath, manual)).Status == 409,
            "Finance overrides are versioned");
        var withOverride = (await SendAsync(HttpMethod.Get, financePath)).Body!;
        check(withOverride["customerContracts"]?["total"]?.GetValue<decimal>() == 5000 &&
            withOverride["customerContracts"]?["automaticTotal"]?.GetValue<decimal>() == 4000 &&
            withOverride["customerContracts"]?["overrideReason"]?.GetValue<string>() == "Onaylı bütçe" &&
            withOverride["projectedProfit"] is null, "Manual total retains automatic total and does not bypass cost classification");
        var financeList = (await SendAsync(HttpMethod.Get, root + "?includeFinance=true&search=PRJ-26031")).Body!;
        check(financeList["finance"]?[target.ToString()]?["customer"]?.GetValue<decimal>() == 5000,
            "Project list and detail share the same finance totals");
        check((await SendAsync(HttpMethod.Put, overridePath,
            new { reason = "Otomatik tutara dön", version = withOverride["version"]!.GetValue<string>() })).Status == 204 &&
            (await SendAsync(HttpMethod.Get, financePath)).Body?["customerContracts"]?["total"]?.GetValue<decimal>() == 4000,
            "Manual total can be removed without changing source contracts");
    }

    private static JsonObject JsonSerializerBody(object value) =>
        (JsonObject)System.Text.Json.JsonSerializer.SerializeToNode(value)!;
}
