// Copyright 2016-2024 SICK AG. All rights reserved.
#pragma once

#include "IDataStream.h"
#include "TypedInfoAccessor.h"

namespace gentlcpp {

class Device;

#ifdef SWIG
class DataStream : public IDataStream
#else
class DataStream : public std::enable_shared_from_this<DataStream>,
                   public IDataStream
#endif
{
public:
  DataStream(const DataStream&) = delete;
  ~DataStream() noexcept override;

  GenTL::DS_HANDLE getHandle() override;

  std::shared_ptr<IEvent> registerEvent(GenTL::EVENT_TYPE_LIST eventType)
    override;
  std::shared_ptr<INewBufferEvent> registerNewBufferEvent() override;

  std::shared_ptr<Port> getPort() override;

  std::shared_ptr<IBuffer> announceBuffer(
    void* pOutBuffer, size_t size, BufferUserData userPointer) override;

  BufferUserData revokeBuffer(std::shared_ptr<const IBuffer> buffer) override;

  /** Queues the buffer with the option to clear it or not. */
  void queueBuffer(std::shared_ptr<IBuffer> buffer) override;

  void flushQueue(GenTL::ACQ_QUEUE_TYPE_LIST operation) override;

  void startAcquisition(GenTL::ACQ_START_FLAGS_LIST startFlags,
                        int64_t numToAcquire) override;
  void stopAcquisition(GenTL::ACQ_STOP_FLAGS_LIST stopFlags) override;

  DataStreamId getId() const override;
  uint64_t getDeliveredCount() const override;
  uint64_t getUnderrunCount() const override;
  size_t getAnnouncedCount() const override;
  size_t getQueuedCount() const override;
  size_t getAwaitingDeliveryCount() const override;
  uint64_t getStartedCount() const override;
  size_t getPayloadSize() const override;
  bool isGrabbing() const override;
  bool definesPayloadSize() const override;
  std::string getTransportLayerType() const override;
  size_t getMaxChunkCount() const override;
  size_t getMinBufferAnnounceCount() const override;
  size_t getBufferAlignment() const override;

  template<typename T>
  T getInfo(GenTL::STREAM_INFO_CMD_LIST command) const
  {
    return mInfo.getInfo<T>(command);
  }

  template<typename T>
  T getInfo(uint32_t customCommand) const
  {
    return getInfo<T>(static_cast<GenTL::STREAM_INFO_CMD_LIST>(customCommand));
  }

#ifdef SWIG
    EXPLODE_TEMPLATE_TYPES(getInfo);
#endif

private:
  friend class Device;

  DataStream(std::shared_ptr<const CApi> cApi,
             std::shared_ptr<Device> device,
             const DataStreamId& dataStreamId);

private:
  std::shared_ptr<const CApi> mCApi;
  // Hold a reference to parent to make sure objects are destructed in correct
  // order
  std::shared_ptr<Device> mParent;
  GenTL::DS_HANDLE mHandle;
  TypedInfoAccessor mInfo;
};

}
