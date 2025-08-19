// Copyright 2016-2024 SICK AG. All rights reserved.
#pragma once

#include "IDeviceInfo.h"
#include "Interface.h"
#include "TypedInfoAccessor.h"

namespace genistream {
class CameraDiscoveryTest;
}

namespace gentlcpp {

class Interface;

class DeviceInfo : public IDeviceInfo
{
public:
  DeviceInfo(const DeviceInfo&) = delete;
  ~DeviceInfo() noexcept override;

  DeviceId getId() const override;
  std::string getVendor() const override;
  std::string getModel() const override;
  std::string getTransportLayerType() const override;
  std::string getDisplayName() const override;
  GenTL::DEVICE_ACCESS_STATUS_LIST getAccessStatus() const override;
  std::string getUserDefinedName() const override;
  std::string getSerialNumber() const override;
  std::string getVersion() const override;

  template<typename T>
  T getInfo(GenTL::DEVICE_INFO_CMD_LIST command) const
  {
    return mInfo.getInfo<T>(command);
  }

  template<typename T>
  T getInfo(uint32_t customCommand) const
  {
    return getInfo<T>(static_cast<GenTL::DEVICE_INFO_CMD_LIST>(customCommand));
  }

  uint32_t getInfoUint32(uint32_t customCommand) override;
  uint64_t getInfoUint64(uint32_t customCommand) override;

  std::shared_ptr<IInterface> getParent() override;

#ifdef SWIG
    EXPLODE_TEMPLATE_TYPES(getInfo);
#endif

private:
  friend class Interface;
  friend class genistream::CameraDiscoveryTest;

  DeviceInfo(std::shared_ptr<const CApi> cApi,
             std::shared_ptr<Interface> iface,
             const DeviceId& deviceId);

private:
  std::shared_ptr<const CApi> mCApi;
  std::shared_ptr<Interface> mParent;
  DeviceId mDeviceId;
  TypedInfoAccessor mInfo;
};

}
