using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SIGO.Core.Models;

namespace SIGO.UI.Services
{
    public sealed class LogbookRenderService
    {
        public string BuildHtmlFragment(DateTime date, IReadOnlyList<LogbookEvent> events)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<section class=\"rdt-addon\">");
            sb.AppendLine("<style>");
            sb.AppendLine(".rdt-addon{font-family:'Segoe UI',Tahoma,Verdana,sans-serif;color:#1f2937;margin:0 auto 18px auto;width:100%;max-width:280mm;box-sizing:border-box;}");
            sb.AppendLine(".rdt-addon__title{font-size:18px;font-weight:700;margin:0 0 4px 0;}");
            sb.AppendLine(".rdt-addon__sub{font-size:12px;color:#6b7280;margin:0 0 8px 0;}");
            sb.AppendLine(".rdt-addon__date{font-size:12px;font-weight:600;margin-bottom:10px;}");
            sb.AppendLine(".rdt-addon__table{width:100%;border-collapse:collapse;table-layout:fixed;}");
            sb.AppendLine(".rdt-addon__table th,.rdt-addon__table td{border:1px solid #d1d5db;padding:6px 8px;vertical-align:top;font-size:12px;white-space:normal;overflow-wrap:anywhere;word-break:break-word;}");
            sb.AppendLine(".rdt-addon__table th{background:#E67E22;color:#fff;text-align:left;}");
            sb.AppendLine(".rdt-addon__table th:nth-child(1),.rdt-addon__table td:nth-child(1){width:8%;}");
            sb.AppendLine(".rdt-addon__table th:nth-child(2),.rdt-addon__table td:nth-child(2){width:13%;}");
            sb.AppendLine(".rdt-addon__table th:nth-child(3),.rdt-addon__table td:nth-child(3){width:9%;}");
            sb.AppendLine(".rdt-addon__table th:nth-child(4),.rdt-addon__table td:nth-child(4){width:13%;}");
            sb.AppendLine(".rdt-addon__table th:nth-child(5),.rdt-addon__table td:nth-child(5){width:13%;}");
            sb.AppendLine(".rdt-addon__table th:nth-child(6),.rdt-addon__table td:nth-child(6){width:14%;}");
            sb.AppendLine(".rdt-addon__table th:nth-child(7),.rdt-addon__table td:nth-child(7){width:30%;white-space:pre-wrap;overflow-wrap:anywhere;word-break:break-word;}");
            sb.AppendLine("@media print{.rdt-addon{margin:4px auto 0 auto;max-width:280mm;page-break-before:auto;break-before:auto;}.rdt-addon__title,.rdt-addon__sub,.rdt-addon__date{page-break-after:avoid;break-after:avoid-page;}.rdt-addon__table tr{page-break-inside:avoid;break-inside:avoid-page;}}");
            sb.AppendLine(".rdt-addon__empty{color:#9ca3af;font-style:italic;text-align:center;}");
            sb.AppendLine("</style>");
            sb.AppendLine("<h2 class=\"rdt-addon__title\">RDT - RELATÓRIO DIÁRIO DE TURNO</h2>");
            sb.AppendLine("<p class=\"rdt-addon__sub\">Registro de atividades operacionais</p>");
            sb.AppendLine($"<div class=\"rdt-addon__date\">Data Operacional: <span id=\"data_operacional\">{date:dd/MM/yyyy}</span></div>");
            sb.AppendLine("<table class=\"rdt-addon__table\">");
            sb.AppendLine("<thead><tr><th>Turma</th><th>Tipo de Evento</th><th>Hora</th><th>Nº de Ordem de Serviço</th><th>Supervisor</th><th>Executantes</th><th>Descrição</th></tr></thead>");
            sb.AppendLine("<tbody>");

            if (events.Count == 0)
            {
                sb.AppendLine("<tr><td colspan=\"7\" class=\"rdt-addon__empty\" id=\"logbook_empty\">Sem registros para esta data operacional.</td></tr>");
            }
            else
            {
                int idx = 1;
                foreach (var item in events.OrderBy(e => e.HoraEvento).ThenBy(e => e.Id))
                {
                    sb.AppendLine("<tr>");
                    sb.AppendLine($"<td id=\"logbook_{idx:D3}_turma\">{System.Net.WebUtility.HtmlEncode(item.TurmaCodigo)}</td>");
                    sb.AppendLine($"<td id=\"logbook_{idx:D3}_tipo\">{System.Net.WebUtility.HtmlEncode(item.TipoEvento)}</td>");
                    sb.AppendLine($"<td id=\"logbook_{idx:D3}_hora\">{System.Net.WebUtility.HtmlEncode(item.HoraEvento)}</td>");
                    sb.AppendLine($"<td id=\"logbook_{idx:D3}_os\">{System.Net.WebUtility.HtmlEncode(item.NumeroOrdemServico)}</td>");
                    sb.AppendLine($"<td id=\"logbook_{idx:D3}_supervisor\">{System.Net.WebUtility.HtmlEncode(item.Supervisor)}</td>");
                    sb.AppendLine($"<td id=\"logbook_{idx:D3}_executantes\">{System.Net.WebUtility.HtmlEncode(item.Executantes)}</td>");
                    sb.AppendLine($"<td id=\"logbook_{idx:D3}_descricao\">{System.Net.WebUtility.HtmlEncode(item.Descricao)}</td>");
                    sb.AppendLine("</tr>");
                    idx++;
                }
            }

            sb.AppendLine("</tbody>");
            sb.AppendLine("</table>");
            sb.AppendLine("</section>");

            return sb.ToString();
        }

        public string BuildHtml(DateTime date, IReadOnlyList<LogbookEvent> events)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html>");
            sb.AppendLine("<html lang=\"pt-BR\">");
            sb.AppendLine("<head>");
            sb.AppendLine("<meta charset=\"UTF-8\">");
            sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\">");
            sb.AppendLine("<title>LOGBOOK - RDT</title>");
            sb.AppendLine("<style>");
            sb.AppendLine("@media print{@page{size:A4;margin:0.5cm;}body{margin:0;background:#fff;}.container{box-shadow:none;}}");
            sb.AppendLine("body{font-family:'Segoe UI',Tahoma,Verdana,sans-serif;margin:16px;background:#f9fafb;color:#1f2937;}");
            sb.AppendLine(".container{width:100%;max-width:210mm;box-sizing:border-box;margin:0 auto;background:#fff;padding:18px;border:1px solid #e5e7eb;border-radius:8px;}");
            sb.AppendLine("h1{font-size:22px;margin:0;} .sub{font-size:12px;color:#6b7280;margin-top:4px;}");
            sb.AppendLine("table{width:100%;border-collapse:collapse;margin-top:16px;table-layout:fixed;}th,td{border:1px solid #d1d5db;padding:8px;vertical-align:top;font-size:12px;white-space:normal;overflow-wrap:anywhere;word-break:break-word;}th{background:#E67E22;color:#fff;text-align:left;font-size:12px;}td:last-child{white-space:pre-wrap;}");
            sb.AppendLine(".empty{color:#9ca3af;font-style:italic;}");
            sb.AppendLine("</style>");
            sb.AppendLine("</head>");
            sb.AppendLine("<body>");
            sb.AppendLine("<div class=\"container\">");
            sb.AppendLine(BuildHtmlFragment(date, events));
            sb.AppendLine("</div>");
            sb.AppendLine("</body>");
            sb.AppendLine("</html>");

            return sb.ToString();
        }
    }
}
