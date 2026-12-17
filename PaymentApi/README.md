# Payment API

The kiosk calls this API on the same Raspberry Pi at `http://127.0.0.1:5001`.
Gateway secrets belong on the Pi only; the kiosk stores a PhonePe MID or
Razorpay Key ID, never a secret.

## Publish for a 64-bit Raspberry Pi

From the solution directory on the development PC:

```powershell
dotnet publish .\PaymentApi\PaymentApi.csproj -c Release -r linux-arm64 --self-contained false -o .\publish\payment-api
```

Install the matching .NET 9 ASP.NET Core runtime on the Pi, then copy the
published files to `/opt/gymlo-payment-api`. This build targets 64-bit Raspberry
Pi OS; use `linux-arm` instead only if the Pi OS is 32-bit.

Create `/etc/gymlo-payment-api.env` on the Pi and fill in the values supplied by
the gateway. Do not commit this file or send it with the kiosk installer:

```ini
Razorpay__KeyId=rzp_test_your_key_id
Razorpay__KeySecret=your_test_key_secret
PhonePe__BaseUrl=your_phonepe_api_base_url
PhonePe__MerchantId=your_phonepe_mid
PhonePe__ProviderId=your_phonepe_provider_id
PhonePe__SaltKey=your_phonepe_salt_key
PhonePe__SaltKeyIndex=your_phonepe_salt_key_index
PhonePe__StoreId=your_phonepe_store_id
PhonePe__Message=GYMLO order payment
PaymentStore__FilePath=/var/lib/gymlo-payment-api/payment-sessions.json
```

Configure only the provider(s) enabled for the merchant account. Razorpay UPI
QR must be activated for that account. Start with Razorpay test credentials;
live credentials and a real payment are not included in this project.

Create the data directory and protect the credentials file:

```sh
sudo mkdir -p /var/lib/gymlo-payment-api
sudo chown pi:pi /var/lib/gymlo-payment-api
sudo chmod 600 /etc/gymlo-payment-api.env
```

Copy `gymlo-payment-api.service` to
`/etc/systemd/system/gymlo-payment-api.service`. Change `User=pi` and `Group=pi`
to the Linux account that owns the kiosk, if different. Then run:

```sh
sudo systemctl daemon-reload
sudo systemctl enable --now gymlo-payment-api
curl http://127.0.0.1:5001/health
sudo journalctl -u gymlo-payment-api -n 50 --no-pager
```

The health endpoint should return `{"status":"ok"}`. The API binds only to
loopback by default; do not expose it directly to the internet.

## Kiosk setup

In the admin payment settings, select PhonePe or Razorpay and enter that
provider's MID or Key ID. Keep the matching secret in the Pi environment file.
The kiosk's default API URL already points to loopback. If it must use another
URL, set `GYMLO_PAYMENT_API_URL` for the kiosk process.

Use the requests in `PaymentApi.http` to check health and exercise create,
status, and cancel flows after configuring gateway test credentials.
