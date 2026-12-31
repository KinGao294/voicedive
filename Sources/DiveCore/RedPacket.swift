import Foundation

/// "抢红包" in WeChat, found on the screen without asking a model, because others are quick too. It opens one when told to; it never waits for them by itself.
public enum RedPacket {
    public static func isAsked(_ s: String) -> Bool {
        let t = Reflex.normalize(s)
        return t.range(of: "^(?:快|赶紧|快点|去|微信)*(?:抢|领|拆开|拆|开|打开|点开|收)(?:一下|个|这个|那个|微信|新|最新的|他的|她的|群里的)*红包(?:快|快点)?$", options: .regularExpression) != nil || t.range(of: "^(?:把)?(?:这个|那个|微信|群里的)*红包(?:抢|领|拆|打开|点开|收)(?:了|掉|一下)?$", options: .regularExpression) != nil
            || ["openredpacket", "opentheredpacket", "grabtheredpacket", "grabredpacket", "opentheredenvelope", "grabtheredenvelope"].contains(t)
    }
    private static let gone = ["已领取", "已被领完", "已过期", "已退还", "Opened", "Expired"]
    /// The newest packet in the open chat that nobody has opened yet: the lowest one on the screen.
    public static func newest(_ items: [ScreenItem]) -> ScreenItem? {
        let done = items.filter { i in i.name.count < 14 && gone.contains { i.name.contains($0) } }
        return items.filter { i in ["微信红包", "WeChat Red Packet", "Red Packet"].contains(i.name) && !done.contains { abs($0.frame.minX - i.frame.minX) < 160 && (0..<90).contains(i.frame.midY - $0.frame.midY) } }.max { $0.frame.midY < $1.frame.midY }
    }
    /// The chat in the list whose last message is a packet; the highest is the latest.
    public static func chat(_ items: [ScreenItem]) -> ScreenItem? {
        items.filter { i in ["[微信红包]", "［微信红包］", "【微信红包】", "[Red Packet]"].contains { i.name.contains($0) } }.min { $0.frame.midY < $1.frame.midY }
    }
    /// The round gold button on an unopened packet.
    public static func button(_ items: [ScreenItem]) -> ScreenItem? { items.first { ["開", "开", "Open"].contains($0.name.trimmingCharacters(in: .whitespaces)) } }
    /// Why there is nothing to open, in WeChat's own words.
    public static func refusal(_ items: [ScreenItem]) -> String? { items.first { i in i.name.count < 40 && ["手慢了", "派完了", "已超过24小时", "在手机上", "手机微信"].contains { i.name.contains($0) } }?.name }
    /// The amount shown once it is open.
    public static func amount(_ items: [ScreenItem]) -> String? {
        items.lazy.compactMap { i in i.name.range(of: #"^[¥￥]?\s*\d{1,5}\.\d{2}\s*元?$"#, options: .regularExpression).map { _ in i.name.filter { $0.isNumber || $0 == "." } } }.first
    }
}
