using EpgTimer;
using Microsoft.Data.SqlClient;
using ModelContextProtocol.Server;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace EdcbLogMcp
{
    /// <summary>
    /// 検索ログの番組を予約する。EDCB の予約を変えるのは、この「予約追加」だけ(変更・削除はしない)。
    /// </summary>
    [McpServerToolType]
    public sealed class ReserveTools
    {
        readonly EdcbDb _db;
        readonly SrvConnection _srv;

        public ReserveTools(EdcbDb db, SrvConnection srv)
        {
            _db = db;
            _srv = srv;
        }

        [McpServerTool(Name = "search_log_reserve", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description("検索ログの番組を、EpgTimerSrv に予約する(予約の追加だけ。変更・削除はできない)。" +
                     "「予約して」と頼まれた時だけ使う。apply=false(既定)は、予約せずに、予約する番組と録画プリセットを返す。apply=true で予約する。" +
                     "予約の前に、サーバーの現在の番組情報と照合し、番組名が違う、放送が終わっている、予約済みの場合は、追加しない。" +
                     "結果の warning があれば、必ず利用者に伝える(チューナー不足で録画できない等)。")]
        public async Task<string> SearchLogReserve(
            [Description("検索結果のID(search_log_results の id)")] long resultId,
            [Description("true で予約する。既定 false は内容の確認だけ")] bool apply = false,
            [Description("録画プリセットの番号(既定0=デフォルト)。使える番号は結果の presets")] int presetId = 0,
            [Description("true で「無効」の予約として登録する(予約一覧に載るが、録画されない)。「無効で」「無効登録」と頼まれた時だけ。既定 false")] bool disabled = false,
            CancellationToken ct = default)
        {
            try
            {
                var rows = await _db.QueryAsync(
                    "SELECT eei.original_network_id, eei.transport_stream_id, eei.service_id, eei.event_id, eei.ShortInfo_event_name " +
                    "FROM searchLogResult slr INNER JOIN EpgEventInfo eei ON slr.epgEventInfoID = eei.ID WHERE slr.ID = @id",
                    r => new { Ids = EventIds.Read(r, 0), Title = r.IsDBNull(4) ? string.Empty : r.GetString(4) },
                    ct, new SqlParameter("@id", SqlDbType.BigInt) { Value = resultId }).ConfigureAwait(false);
                if (rows.Count == 0) { return Out.Error("ID " + resultId + " の検索結果はありません。"); }

                var target = rows[0];
                ushort onid = (ushort)target.Ids.OriginalNetworkId;
                ushort tsid = (ushort)target.Ids.TransportStreamId;
                ushort sid = (ushort)target.Ids.ServiceId;
                ushort eid = (ushort)target.Ids.EventId;
                ulong pgId = (ulong)onid << 48 | (ulong)tsid << 32 | (ulong)sid << 16 | eid;

                CtrlCmdUtil cmd = _srv.Create();

                // イベントIDは使い回されるので、サーバーの現在の番組情報と照合する
                var info = new EpgEventInfo();
                ErrCode err = cmd.SendGetPgInfo(pgId, ref info);
                if (err != ErrCode.CMD_SUCCESS)
                {
                    return Out.Error("サーバーの番組表に、この番組がありません(" + err + ")。番組表が更新されたか、サーバーに接続できません。");
                }
                string currentTitle = info.ShortInfo == null ? string.Empty : info.ShortInfo.event_name;
                if (NormalizeTitle(currentTitle) != NormalizeTitle(target.Title))
                {
                    return Out.Error("サーバーの番組表では、同じIDの番組名が違います。検索ログ: 「" + target.Title + "」 / 現在: 「" + currentTitle + "」。予約していません。");
                }
                if (info.StartTimeFlag == 0) { return Out.Error("開始時刻が未定の番組は、予約できません。"); }
                uint duration = info.DurationFlag == 0 ? 300 : info.durationSec;
                if (info.start_time.AddSeconds(duration) < DateTime.Now) { return Out.Error("放送が終わっています。予約していません。"); }

                var presets = SrvConnection.LoadRecPresets(cmd);
                if (!presets.TryGetValue(presetId, out var preset))
                {
                    return Out.Error("録画プリセット " + presetId + " はありません。使える番号: " +
                                     string.Join("、", presets.Select(p => p.Key + "=" + p.Value.Name)));
                }

                var services = new List<EpgServiceInfo>();
                string station = string.Empty;
                if (cmd.SendEnumService(ref services) == ErrCode.CMD_SUCCESS)
                {
                    station = services.Where(s => s.ONID == onid && s.TSID == tsid && s.SID == sid)
                                      .Select(s => s.service_name).FirstOrDefault() ?? string.Empty;
                }

                var program = new
                {
                    title = currentTitle,
                    start = Out.Time(info.start_time),
                    durationMinutes = duration / 60,
                    station,
                };
                if (disabled) { preset.Data.IsEnable = false; }
                var presetList = presets.Select(p => new { id = p.Key, name = p.Value.Name }).ToList();

                ReserveData existing = FindReserve(cmd, onid, tsid, sid, eid);
                if (existing != null)
                {
                    return Out.Json(new { reserved = false, alreadyReserved = true, program, reserve = Describe(existing), warning = Warning(existing) });
                }
                if (!apply)
                {
                    return Out.Json(new { reserved = false, apply, program, preset = new { id = presetId, name = preset.Name, recSetting = Settings(preset.Data) }, presets = presetList });
                }

                var reserve = new ReserveData
                {
                    Title = currentTitle,
                    StartTime = info.start_time,
                    StartTimeEpg = info.start_time,
                    DurationSecond = duration,
                    StationName = station,
                    OriginalNetworkID = onid,
                    TransportStreamID = tsid,
                    ServiceID = sid,
                    EventID = eid,
                    RecSetting = preset.Data,
                };
                err = cmd.SendAddReserve(new List<ReserveData> { reserve });
                if (err != ErrCode.CMD_SUCCESS) { return Out.Error("予約の追加に失敗しました: " + err); }

                ReserveData added = FindReserve(cmd, onid, tsid, sid, eid);
                if (added == null) { return Out.Error("予約の追加は受け付けられましたが、予約一覧に見つかりません。EpgTimer で確認してください。"); }
                return Out.Json(new { reserved = true, program, preset = new { id = presetId, name = preset.Name }, reserve = Describe(added), warning = disabled && !added.RecSetting.IsEnable ? null : Warning(added) });
            }
            catch (Exception ex)
            {
                return Out.Error(ex.Message);
            }
        }

        /// <summary>[字] [再] などの記号と空白の違いは無視して、番組名を比べる</summary>
        static string NormalizeTitle(string title)
        {
            return Regex.Replace(title ?? string.Empty, @"\[[^\]]{1,4}\]|\s", string.Empty);
        }

        static ReserveData FindReserve(CtrlCmdUtil cmd, ushort onid, ushort tsid, ushort sid, ushort eid)
        {
            var list = new List<ReserveData>();
            ErrCode err = cmd.SendEnumReserve(ref list);
            if (err != ErrCode.CMD_SUCCESS) { throw new InvalidOperationException("予約一覧を読めませんでした: " + err); }
            return list.FirstOrDefault(r => r.OriginalNetworkID == onid && r.TransportStreamID == tsid && r.ServiceID == sid && r.EventID == eid);
        }

        static object Describe(ReserveData r)
        {
            return new { reserveId = r.ReserveID, start = Out.Time(r.StartTime), recSetting = Settings(r.RecSetting) };
        }

        static readonly string[] RecModeNames = { "全サービス", "指定サービスのみ", "全サービス(デコード処理なし)", "指定サービスのみ(デコード処理なし)", "視聴" };

        /// <summary>録画設定の全項目</summary>
        internal static object Settings(RecSettingData s)
        {
            return new
            {
                enabled = s.IsEnable,
                recMode = s.RecMode < RecModeNames.Length ? RecModeNames[s.RecMode] : s.RecMode.ToString(),
                priority = s.Priority,
                eventRelayFollow = s.TuijyuuFlag != 0,
                pittari = s.PittariFlag != 0,
                serviceMode = s.ServiceMode,
                margin = s.UseMargineFlag == 0 ? (object)"サーバーの既定値" : new { startSeconds = s.StartMargine, endSeconds = s.EndMargine },
                continueRec = s.ContinueRecFlag != 0,
                partialRec = s.PartialRecFlag,
                tunerId = s.TunerID == 0 ? "自動" : s.TunerID.ToString("X8"),
                suspendMode = s.SuspendMode,
                reboot = s.RebootFlag != 0,
                batFile = s.BatFilePath,
                recTag = s.RecTag,
                folders = s.RecFolderList.Select(f => new { folder = f.RecFolder, writePlugIn = f.WritePlugIn, recNamePlugIn = f.RecNamePlugIn }),
            };
        }

        internal static string Warning(ReserveData r)
        {
            if (!r.RecSetting.IsEnable) { return "この予約は「無効」なので、録画されません。"; }
            if (r.OverlapMode == 2) { return "チューナーが足りないため、録画できません。"; }
            if (r.OverlapMode == 1) { return "他の予約と重なり、チューナー不足の予約があります。"; }
            return null;
        }
    }
}
